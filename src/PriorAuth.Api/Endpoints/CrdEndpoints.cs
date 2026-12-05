using System.Text.Json.Nodes;
using PriorAuth.Api.Fhir;
using PriorAuth.Api.Rules;

namespace PriorAuth.Api.Endpoints;

/// <summary>
/// A CDS Hooks service in the style of Da Vinci CRD. On order-sign it tells the ordering
/// clinician which draft orders need prior authorization and what documentation to attach.
/// </summary>
public static class CrdEndpoints
{
    public const string ServiceId = "prior-auth-check";

    public static void MapCrdEndpoints(this IEndpointRouteBuilder app)
    {
        app.MapGet("/cds-services", () => new
        {
            services = new[]
            {
                new
                {
                    hook = "order-sign",
                    id = ServiceId,
                    title = "Prior authorization check",
                    description = "Says whether each draft order needs prior authorization under the sandbox payer policy.",
                },
            },
        });

        app.MapPost($"/cds-services/{ServiceId}", async (HttpRequest http, CoverageRules rules, CancellationToken ct) =>
        {
            var body = await FhirJson.ReadBodyAsync(http, ct);
            var orders = body?["context"]?["draftOrders"];
            if (orders is null)
            {
                return Results.BadRequest(new { error = "context.draftOrders is required." });
            }

            var cards = FhirJson.Objects(orders, "entry")
                .Select(e => e["resource"] as JsonObject)
                .OfType<JsonObject>()
                .SelectMany(OrderCodes)
                .Distinct()
                .Select(code => Card(code, rules))
                .ToList();

            return Results.Ok(new { cards });
        });
    }

    private static IEnumerable<string> OrderCodes(JsonObject resource) =>
        FhirJson.Str(resource, "resourceType") switch
        {
            "ServiceRequest" => FhirJson.Codes(resource["code"]),
            "DeviceRequest" => FhirJson.Codes(resource["codeCodeableConcept"]),
            _ => [],
        };

    private static object Card(string code, CoverageRules rules)
    {
        var source = new { label = rules.Payer };
        var rule = rules.Find(code);
        if (rule is null)
        {
            return new
            {
                summary = $"Coverage rules unknown for {code}",
                indicator = "warning",
                detail = "This service is not in the sandbox policy. A submitted request will be pended for manual review.",
                source,
            };
        }

        if (!rule.RequiresAuth)
        {
            return new
            {
                summary = $"No prior authorization needed: {rule.Display}",
                indicator = "info",
                detail = "You can place this order without a prior authorization request.",
                source,
            };
        }

        var docs = rule.RequiredDocumentation.Count > 0
            ? $"Attach: {string.Join(", ", rule.RequiredDocumentation)}."
            : "No documentation is required up front.";

        return new
        {
            summary = $"Prior authorization required: {rule.Display}",
            indicator = "warning",
            detail = $"Submit a PAS request before scheduling. {docs}",
            source,
        };
    }
}
