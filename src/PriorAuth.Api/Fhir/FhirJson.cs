using System.Text.Json;
using System.Text.Json.Nodes;

namespace PriorAuth.Api.Fhir;

/// <summary>Small helpers for reading and writing FHIR R4 JSON without a full SDK.</summary>
public static class FhirJson
{
    public const string ContentType = "application/fhir+json";

    private static readonly JsonSerializerOptions WriteOptions = new() { WriteIndented = true };

    public static string? Str(JsonNode? node, string property)
    {
        if (node is not JsonObject obj || !obj.TryGetPropertyValue(property, out var value) || value is null)
        {
            return null;
        }

        return value.GetValueKind() == JsonValueKind.String ? value.GetValue<string>() : null;
    }

    public static JsonArray Arr(JsonNode? node, string property) =>
        node is JsonObject obj && obj[property] is JsonArray array ? array : [];

    public static IEnumerable<JsonObject> Objects(JsonNode? node, string property) =>
        Arr(node, property).OfType<JsonObject>();

    /// <summary>Codes from every coding in a CodeableConcept.</summary>
    public static IEnumerable<string> Codes(JsonNode? codeableConcept) =>
        Objects(codeableConcept, "coding")
            .Select(c => Str(c, "code"))
            .OfType<string>();

    /// <summary>Resolves a reference such as "Patient/123" or "urn:uuid:..." against the entries of a Bundle.</summary>
    public static JsonObject? Resolve(JsonNode? bundle, string? reference)
    {
        if (string.IsNullOrWhiteSpace(reference))
        {
            return null;
        }

        foreach (var entry in Objects(bundle, "entry"))
        {
            if (entry["resource"] is not JsonObject resource)
            {
                continue;
            }

            var fullUrl = Str(entry, "fullUrl");
            var typeAndId = $"{Str(resource, "resourceType")}/{Str(resource, "id")}";
            if (reference == fullUrl
                || reference == typeAndId
                || (fullUrl is not null && fullUrl.EndsWith("/" + reference, StringComparison.Ordinal)))
            {
                return resource;
            }
        }

        return null;
    }

    public static JsonObject OperationOutcome(IEnumerable<string> problems, string code = "invalid") =>
        new()
        {
            ["resourceType"] = "OperationOutcome",
            ["issue"] = new JsonArray(problems
                .Select(p => (JsonNode)new JsonObject
                {
                    ["severity"] = "error",
                    ["code"] = code,
                    ["diagnostics"] = p,
                })
                .ToArray()),
        };

    public static IResult Result(JsonNode body, int statusCode = StatusCodes.Status200OK) =>
        Results.Content(body.ToJsonString(WriteOptions), ContentType, statusCode: statusCode);

    public static async Task<JsonNode?> ReadBodyAsync(HttpRequest request, CancellationToken ct)
    {
        try
        {
            return await JsonNode.ParseAsync(request.Body, cancellationToken: ct);
        }
        catch (JsonException)
        {
            return null;
        }
    }
}
