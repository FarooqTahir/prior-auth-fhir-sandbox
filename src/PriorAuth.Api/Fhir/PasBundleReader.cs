using System.Text.Json.Nodes;

namespace PriorAuth.Api.Fhir;

public sealed record PasItem(int Sequence, string? System, string Code, string? Display);

public sealed record PasSubmission(
    string ClaimIdentifier,
    string? PatientReference,
    string PatientName,
    string? PayerName,
    IReadOnlyList<PasItem> Items,
    IReadOnlyList<string> Diagnoses,
    IReadOnlyList<string> Documentation);

public sealed record ReadResult<T>(T? Value, IReadOnlyList<string> Errors)
    where T : class
{
    public bool Ok => Value is not null && Errors.Count == 0;
}

/// <summary>
/// Reads the parts of a Da Vinci PAS request Bundle that the sandbox needs: the Claim,
/// its Patient and Coverage, the requested items, the diagnoses and the attached documentation codes.
/// </summary>
public static class PasBundleReader
{
    public static ReadResult<PasSubmission> ReadSubmit(JsonNode? bundle)
    {
        var errors = new List<string>();
        var claim = FindClaim(bundle, errors);
        if (claim is null)
        {
            return new ReadResult<PasSubmission>(null, errors);
        }

        if (FhirJson.Str(claim, "use") != "preauthorization")
        {
            errors.Add("Claim.use must be 'preauthorization'.");
        }

        var identifier = ClaimIdentifier(claim);
        if (identifier is null)
        {
            errors.Add("Claim.identifier[0].value is required so the request can be inquired later.");
        }

        var patientRef = FhirJson.Str(claim["patient"], "reference");
        var patient = FhirJson.Resolve(bundle, patientRef);
        if (patient is null)
        {
            errors.Add("Claim.patient must reference a Patient included in the Bundle.");
        }

        var insurance = FhirJson.Objects(claim, "insurance").FirstOrDefault();
        var coverage = FhirJson.Resolve(bundle, FhirJson.Str(insurance?["coverage"], "reference"));
        if (coverage is null)
        {
            errors.Add("Claim.insurance[0].coverage must reference a Coverage included in the Bundle.");
        }

        var items = new List<PasItem>();
        foreach (var item in FhirJson.Objects(claim, "item"))
        {
            var sequence = item["sequence"]?.GetValue<int>() ?? items.Count + 1;
            var coding = FhirJson.Objects(item["productOrService"], "coding").FirstOrDefault();
            var code = FhirJson.Str(coding, "code");
            if (code is null)
            {
                errors.Add($"Claim.item[{sequence}].productOrService needs a coding with a code.");
                continue;
            }

            items.Add(new PasItem(sequence, FhirJson.Str(coding, "system"), code, FhirJson.Str(coding, "display")));
        }

        if (items.Count == 0 && errors.Count == 0)
        {
            errors.Add("Claim.item must contain at least one requested service.");
        }

        if (errors.Count > 0)
        {
            return new ReadResult<PasSubmission>(null, errors);
        }

        var diagnoses = FhirJson.Objects(claim, "diagnosis")
            .SelectMany(d => FhirJson.Codes(d["diagnosisCodeableConcept"]))
            .ToList();

        var documentation = FhirJson.Objects(claim, "supportingInfo")
            .SelectMany(s => FhirJson.Codes(s["code"]))
            .ToList();

        var submission = new PasSubmission(
            identifier!,
            patientRef,
            PatientName(patient!),
            PayerName(bundle, coverage!),
            items,
            diagnoses,
            documentation);

        return new ReadResult<PasSubmission>(submission, errors);
    }

    /// <summary>Reads the claim identifier from an inquire Bundle.</summary>
    public static ReadResult<string> ReadInquire(JsonNode? bundle)
    {
        var errors = new List<string>();
        var claim = FindClaim(bundle, errors);
        var identifier = claim is null ? null : ClaimIdentifier(claim);
        if (claim is not null && identifier is null)
        {
            errors.Add("Claim.identifier[0].value is required to find the original request.");
        }

        return new ReadResult<string>(identifier, errors);
    }

    private static JsonObject? FindClaim(JsonNode? bundle, List<string> errors)
    {
        if (FhirJson.Str(bundle, "resourceType") != "Bundle")
        {
            errors.Add("The request body must be a FHIR Bundle.");
            return null;
        }

        var claim = FhirJson.Objects(bundle, "entry")
            .Select(e => e["resource"] as JsonObject)
            .FirstOrDefault(r => FhirJson.Str(r, "resourceType") == "Claim");

        if (claim is null)
        {
            errors.Add("The Bundle must contain a Claim resource.");
        }

        return claim;
    }

    private static string? ClaimIdentifier(JsonObject claim) =>
        FhirJson.Str(FhirJson.Objects(claim, "identifier").FirstOrDefault(), "value");

    private static string PatientName(JsonObject patient)
    {
        var name = FhirJson.Objects(patient, "name").FirstOrDefault();
        var given = FhirJson.Arr(name, "given").Select(g => g?.GetValue<string>()).FirstOrDefault();
        var family = FhirJson.Str(name, "family");
        var full = string.Join(' ', new[] { given, family }.Where(s => !string.IsNullOrWhiteSpace(s)));
        return full.Length > 0 ? full : "Unnamed patient";
    }

    private static string? PayerName(JsonNode? bundle, JsonObject coverage)
    {
        var payor = FhirJson.Objects(coverage, "payor").FirstOrDefault();
        return FhirJson.Str(payor, "display")
            ?? FhirJson.Str(FhirJson.Resolve(bundle, FhirJson.Str(payor, "reference")), "name");
    }
}
