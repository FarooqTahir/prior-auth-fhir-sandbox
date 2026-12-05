using PriorAuth.Api.Rules;
using PriorAuth.Api.Store;

namespace PriorAuth.Api.Endpoints;

public sealed record ReviewDecision(string Decision, string? Reason);

/// <summary>Plain JSON endpoints for the viewer and for simulating a utilization reviewer.</summary>
public static class ReviewEndpoints
{
    public static void MapReviewEndpoints(this IEndpointRouteBuilder app)
    {
        var api = app.MapGroup("/api");

        api.MapGet("/requests", (RequestStore store) => store.All().Select(Summary));

        api.MapGet("/requests/{id}", (string id, RequestStore store) =>
            store.Get(id) is { } request ? Results.Ok(Summary(request)) : Results.NotFound());

        api.MapGet("/rules", (CoverageRules rules) => new { rules.Payer, Rules = rules.All });

        api.MapPost("/requests/{id}/items/{sequence:int}/decision", (string id, int sequence, ReviewDecision body, RequestStore store, TimeProvider clock) =>
        {
            var request = store.Get(id);
            var item = request?.Items.FirstOrDefault(i => i.Sequence == sequence);
            if (request is null || item is null)
            {
                return Results.NotFound();
            }

            if (item.Decision != Decision.Pended)
            {
                return Results.Conflict(new { error = $"Item {sequence} is already {item.Decision}." });
            }

            var decision = body.Decision?.ToLowerInvariant() switch
            {
                "approve" => Decision.Approved,
                "deny" => Decision.Denied,
                _ => (Decision?)null,
            };
            if (decision is null)
            {
                return Results.BadRequest(new { error = "decision must be 'approve' or 'deny'." });
            }

            var now = clock.GetUtcNow();
            request.Lock(() =>
            {
                item.Decision = decision.Value;
                item.Reason = body.Reason ?? (decision == Decision.Approved
                    ? "Approved by clinical reviewer."
                    : "Denied by clinical reviewer.");
                item.AuthNumber = decision == Decision.Approved ? PasEndpoints.NewAuthNumber(now) : null;
            });
            request.Record(now, $"Reviewer set item {sequence} to {item.Decision}. {item.Reason}");
            request.CompleteIfDecided(now);

            return Results.Ok(Summary(request));
        });
    }

    private static object Summary(PriorAuthRequest r) => new
    {
        r.Id,
        r.ClaimIdentifier,
        r.PatientName,
        r.Payer,
        r.Status,
        r.SubmittedAt,
        r.DecidedAt,
        r.DecisionSeconds,
        Items = r.Items.Select(i => new { i.Sequence, i.Code, i.Display, Decision = i.Decision.ToString(), i.Reason, i.AuthNumber }),
        r.Events,
    };
}
