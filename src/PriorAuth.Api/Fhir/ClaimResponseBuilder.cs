using System.Text.Json.Nodes;
using PriorAuth.Api.Rules;
using PriorAuth.Api.Store;

namespace PriorAuth.Api.Fhir;

/// <summary>
/// Builds a ClaimResponse shaped after the Da Vinci PAS profile. Each item carries the PAS
/// reviewAction extension with an X12 306 action code: A1 certified, A3 not certified, A4 pended.
/// </summary>
public static class ClaimResponseBuilder
{
    public const string ClaimResponseProfile = "http://hl7.org/fhir/us/davinci-pas/StructureDefinition/profile-claimresponse";
    public const string ReviewActionUrl = "http://hl7.org/fhir/us/davinci-pas/StructureDefinition/extension-reviewAction";
    public const string X12ActionSystem = "https://codesystem.x12.org/005010/306";

    public static string ActionCode(Decision decision) => decision switch
    {
        Decision.Approved => "A1",
        Decision.Denied => "A3",
        _ => "A4",
    };

    public static JsonObject Bundle(PriorAuthRequest request, DateTimeOffset now)
    {
        var claimResponse = ClaimResponse(request, now);
        return new JsonObject
        {
            ["resourceType"] = "Bundle",
            ["id"] = Guid.NewGuid().ToString(),
            ["type"] = "collection",
            ["timestamp"] = now.ToString("o"),
            ["entry"] = new JsonArray(new JsonObject
            {
                ["fullUrl"] = $"urn:uuid:{Guid.NewGuid()}",
                ["resource"] = claimResponse,
            }),
        };
    }

    public static JsonObject ClaimResponse(PriorAuthRequest request, DateTimeOffset now)
    {
        var items = new JsonArray();
        var notes = new JsonArray();
        var noteNumber = 1;
        string? authNumber = null;

        request.Lock(() =>
        {
            foreach (var item in request.Items.OrderBy(i => i.Sequence))
            {
                var reviewAction = new JsonArray
                {
                    new JsonObject
                    {
                        ["url"] = "reviewActionCode",
                        ["valueCodeableConcept"] = new JsonObject
                        {
                            ["coding"] = new JsonArray(new JsonObject
                            {
                                ["system"] = X12ActionSystem,
                                ["code"] = ActionCode(item.Decision),
                                ["display"] = item.Decision.ToString(),
                            }),
                        },
                    },
                };

                if (item.AuthNumber is not null)
                {
                    reviewAction.Add(new JsonObject { ["url"] = "number", ["valueString"] = item.AuthNumber });
                    authNumber ??= item.AuthNumber;
                }

                items.Add(new JsonObject
                {
                    ["itemSequence"] = item.Sequence,
                    ["noteNumber"] = new JsonArray(noteNumber),
                    ["adjudication"] = new JsonArray(new JsonObject
                    {
                        ["extension"] = new JsonArray(new JsonObject
                        {
                            ["url"] = ReviewActionUrl,
                            ["extension"] = reviewAction,
                        }),
                        ["category"] = new JsonObject
                        {
                            ["coding"] = new JsonArray(new JsonObject
                            {
                                ["system"] = "http://terminology.hl7.org/CodeSystem/adjudication",
                                ["code"] = "submitted",
                            }),
                        },
                    }),
                });

                notes.Add(new JsonObject
                {
                    ["number"] = noteNumber,
                    ["type"] = "display",
                    ["text"] = item.Reason,
                });
                noteNumber++;
            }
        });

        var response = new JsonObject
        {
            ["resourceType"] = "ClaimResponse",
            ["id"] = request.Id,
            ["meta"] = new JsonObject { ["profile"] = new JsonArray(ClaimResponseProfile) },
            ["identifier"] = new JsonArray(new JsonObject
            {
                ["system"] = "urn:prior-auth-sandbox:claimresponse",
                ["value"] = request.Id,
            }),
            ["status"] = "active",
            ["type"] = new JsonObject
            {
                ["coding"] = new JsonArray(new JsonObject
                {
                    ["system"] = "http://terminology.hl7.org/CodeSystem/claim-type",
                    ["code"] = "professional",
                }),
            },
            ["use"] = "preauthorization",
            ["patient"] = new JsonObject
            {
                ["reference"] = request.PatientReference,
                ["display"] = request.PatientName,
            },
            ["created"] = now.ToString("o"),
            ["insurer"] = new JsonObject { ["display"] = request.Payer ?? "Sandbox Health Plan" },
            ["request"] = new JsonObject
            {
                ["identifier"] = new JsonObject { ["value"] = request.ClaimIdentifier },
            },
            ["outcome"] = request.IsPending ? "queued" : "complete",
            ["disposition"] = request.Status,
            ["item"] = items,
            ["processNote"] = notes,
        };

        if (authNumber is not null)
        {
            response["preAuthRef"] = authNumber;
        }

        return response;
    }
}
