using System.Collections.Concurrent;
using PriorAuth.Api.Rules;

namespace PriorAuth.Api.Store;

public sealed class ItemState
{
    public required int Sequence { get; init; }
    public required string Code { get; init; }
    public string? Display { get; init; }
    public Decision Decision { get; set; }
    public required string Reason { get; set; }
    public string? AuthNumber { get; set; }
}

public sealed record TimelineEvent(DateTimeOffset At, string Text);

public sealed class PriorAuthRequest
{
    private readonly object _gate = new();

    public required string Id { get; init; }
    public required string ClaimIdentifier { get; init; }
    public string? PatientReference { get; init; }
    public required string PatientName { get; init; }
    public string? Payer { get; init; }
    public required DateTimeOffset SubmittedAt { get; init; }
    public DateTimeOffset? DecidedAt { get; private set; }
    public required List<ItemState> Items { get; init; }
    public List<TimelineEvent> Events { get; } = [];

    public bool IsPending => Items.Any(i => i.Decision == Decision.Pended);

    public string Status => Items switch
    {
        _ when IsPending => "Pending review",
        _ when Items.All(i => i.Decision == Decision.Approved) => "Approved",
        _ when Items.All(i => i.Decision == Decision.Denied) => "Denied",
        _ => "Partly approved",
    };

    public double? DecisionSeconds => DecidedAt is { } decided
        ? Math.Round((decided - SubmittedAt).TotalSeconds, 3)
        : null;

    public void Record(DateTimeOffset at, string text)
    {
        lock (_gate)
        {
            Events.Add(new TimelineEvent(at, text));
        }
    }

    /// <summary>Stamps the final decision once no item is pended. Safe to call repeatedly.</summary>
    public void CompleteIfDecided(DateTimeOffset at)
    {
        lock (_gate)
        {
            if (!IsPending && DecidedAt is null)
            {
                DecidedAt = at;
                Events.Add(new TimelineEvent(at, $"Final decision: {Status}"));
            }
        }
    }

    public void Lock(Action action)
    {
        lock (_gate)
        {
            action();
        }
    }
}

/// <summary>In-memory store. Restarting the sandbox clears it, which is what a test sandbox wants.</summary>
public sealed class RequestStore
{
    private readonly ConcurrentDictionary<string, PriorAuthRequest> _byId = new();
    private readonly ConcurrentDictionary<string, string> _idByClaimIdentifier = new();

    public void Add(PriorAuthRequest request)
    {
        _byId[request.Id] = request;
        _idByClaimIdentifier[request.ClaimIdentifier] = request.Id;
    }

    public PriorAuthRequest? Get(string id) => _byId.GetValueOrDefault(id);

    public PriorAuthRequest? FindByClaimIdentifier(string identifier) =>
        _idByClaimIdentifier.TryGetValue(identifier, out var id) ? Get(id) : null;

    public IReadOnlyList<PriorAuthRequest> All() =>
        _byId.Values.OrderByDescending(r => r.SubmittedAt).ToList();
}
