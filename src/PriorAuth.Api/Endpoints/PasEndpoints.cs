using System.Security.Cryptography;
using System.Text.Json.Nodes;
using PriorAuth.Api.Fhir;
using PriorAuth.Api.Rules;
using PriorAuth.Api.Store;

namespace PriorAuth.Api.Endpoints;

public static class PasEndpoints
{
    public static void MapFhirMetadata(this IEndpointRouteBuilder app)
    {
        app.MapGet("/fhir/metadata", (TimeProvider clock) => FhirJson.Result(new JsonObject
        {
            ["resourceType"] = "CapabilityStatement",
            ["status"] = "active",
            ["date"] = clock.GetUtcNow().ToString("yyyy-MM-dd"),
            ["kind"] = "instance",
            ["software"] = new JsonObject { ["name"] = "prior-auth-fhir-sandbox" },
            ["fhirVersion"] = "4.0.1",
            ["format"] = new JsonArray("json"),
            ["implementationGuide"] = new JsonArray(
                "http://hl7.org/fhir/us/davinci-pas/ImplementationGuide/hl7.fhir.us.davinci-pas",
                "http://hl7.org/fhir/us/davinci-crd/ImplementationGuide/hl7.fhir.us.davinci-crd"),
            ["rest"] = new JsonArray(new JsonObject
            {
                ["mode"] = "server",
                ["resource"] = new JsonArray(new JsonObject
                {
                    ["type"] = "Claim",
                    ["operation"] = new JsonArray(
                        new JsonObject
                        {
                            ["name"] = "submit",
                            ["definition"] = "http://hl7.org/fhir/us/davinci-pas/OperationDefinition/Claim-submit",
                        },
                        new JsonObject
                        {
                            ["name"] = "inquire",
                            ["definition"] = "http://hl7.org/fhir/us/davinci-pas/OperationDefinition/Claim-inquiry",
                        }),
                }),
            }),
        }));
    }

    public static void MapPasEndpoints(this IEndpointRouteBuilder app)
    {
        app.MapPost("/fhir/Claim/$submit", async (HttpRequest http, CoverageRules rules, RequestStore store, TimeProvider clock, CancellationToken ct) =>
        {
            var body = await FhirJson.ReadBodyAsync(http, ct);
            var read = PasBundleReader.ReadSubmit(body);
            if (!read.Ok)
            {
                return FhirJson.Result(FhirJson.OperationOutcome(read.Errors), StatusCodes.Status400BadRequest);
            }

            var submission = read.Value!;
            var now = clock.GetUtcNow();
            var request = new PriorAuthRequest
            {
                Id = NewId(),
                ClaimIdentifier = submission.ClaimIdentifier,
                PatientReference = submission.PatientReference,
                PatientName = submission.PatientName,
                Payer = submission.PayerName ?? rules.Payer,
                SubmittedAt = now,
                Items = submission.Items.Select(item =>
                {
                    var result = rules.Evaluate(item.Code, submission.Diagnoses, submission.Documentation);
                    return new ItemState
                    {
                        Sequence = item.Sequence,
                        Code = item.Code,
                        Display = item.Display ?? result.Display,
                        Decision = result.Decision,
                        Reason = result.Reason,
                        AuthNumber = result.Decision == Decision.Approved ? NewAuthNumber(now) : null,
                    };
                }).ToList(),
            };

            request.Record(now, $"Submitted with {request.Items.Count} item(s)");
            foreach (var item in request.Items)
            {
                request.Record(now, $"Item {item.Sequence} ({item.Code}): {item.Decision}. {item.Reason}");
            }

            request.CompleteIfDecided(now);

            store.Add(request);
            return FhirJson.Result(ClaimResponseBuilder.Bundle(request, now));
        });

        app.MapPost("/fhir/Claim/$inquire", async (HttpRequest http, RequestStore store, TimeProvider clock, CancellationToken ct) =>
        {
            var body = await FhirJson.ReadBodyAsync(http, ct);
            var read = PasBundleReader.ReadInquire(body);
            if (!read.Ok)
            {
                return FhirJson.Result(FhirJson.OperationOutcome(read.Errors), StatusCodes.Status400BadRequest);
            }

            var request = store.FindByClaimIdentifier(read.Value!);
            if (request is null)
            {
                return FhirJson.Result(
                    FhirJson.OperationOutcome([$"No prior authorization found for claim identifier '{read.Value}'."], "not-found"),
                    StatusCodes.Status404NotFound);
            }

            var now = clock.GetUtcNow();
            request.Record(now, "Inquiry received");
            return FhirJson.Result(ClaimResponseBuilder.Bundle(request, now));
        });
    }

    internal static string NewId() => Convert.ToHexStringLower(RandomNumberGenerator.GetBytes(6));

    internal static string NewAuthNumber(DateTimeOffset now) =>
        $"PA-{now:yyyyMMdd}-{Convert.ToHexString(RandomNumberGenerator.GetBytes(3))}";
}
