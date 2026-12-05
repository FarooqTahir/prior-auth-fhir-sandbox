using System.Text.Json;
using System.Text.Json.Serialization;

namespace PriorAuth.Api.Rules;

public enum Decision
{
    Approved,
    Denied,
    Pended,
}

public sealed record CoverageRule(
    string Code,
    string System,
    string Display,
    bool RequiresAuth,
    IReadOnlyList<string> AutoApproveDiagnoses,
    IReadOnlyList<string> RequiredDocumentation);

public sealed record RuleResult(Decision Decision, string Reason, string? Display);

/// <summary>
/// Sandbox coverage policy. Each service code maps to one rule. The decision order is:
/// no rule means pend, no auth needed means approve, missing documents means pend,
/// no auto-approve list means pend for clinical review, an unsupported diagnosis means deny.
/// </summary>
public sealed class CoverageRules
{
    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        PropertyNameCaseInsensitive = true,
    };

    private readonly Dictionary<string, CoverageRule> _byCode;

    public CoverageRules(string payer, IEnumerable<CoverageRule> rules)
    {
        Payer = payer;
        _byCode = rules.ToDictionary(r => r.Code, StringComparer.OrdinalIgnoreCase);
    }

    public string Payer { get; }

    public IReadOnlyCollection<CoverageRule> All => _byCode.Values;

    public static CoverageRules Load(string path)
    {
        var json = File.ReadAllText(path);
        var file = JsonSerializer.Deserialize<RulesFile>(json, JsonOptions)
            ?? throw new InvalidOperationException($"Rules file {path} is empty.");
        return new CoverageRules(file.Payer, file.Rules);
    }

    public CoverageRule? Find(string code) => _byCode.GetValueOrDefault(code);

    public RuleResult Evaluate(string code, IReadOnlyCollection<string> diagnoses, IReadOnlyCollection<string> documentation)
    {
        var rule = Find(code);
        if (rule is null)
        {
            return new RuleResult(Decision.Pended, $"Service {code} is not in the sandbox policy. Sent for manual review.", null);
        }

        if (!rule.RequiresAuth)
        {
            return new RuleResult(Decision.Approved, "No prior authorization is required for this service.", rule.Display);
        }

        var missing = rule.RequiredDocumentation
            .Where(d => !documentation.Contains(d, StringComparer.OrdinalIgnoreCase))
            .ToList();
        if (missing.Count > 0)
        {
            return new RuleResult(Decision.Pended, $"Missing documentation: {string.Join(", ", missing)}.", rule.Display);
        }

        if (rule.AutoApproveDiagnoses.Count == 0)
        {
            return new RuleResult(Decision.Pended, "This service always goes to clinical review.", rule.Display);
        }

        var match = diagnoses.FirstOrDefault(d => rule.AutoApproveDiagnoses.Contains(d, StringComparer.OrdinalIgnoreCase));
        if (match is not null)
        {
            return new RuleResult(Decision.Approved, $"Meets sandbox criteria with diagnosis {match}.", rule.Display);
        }

        return new RuleResult(
            Decision.Denied,
            $"Diagnosis does not meet sandbox criteria. Accepted codes: {string.Join(", ", rule.AutoApproveDiagnoses)}.",
            rule.Display);
    }

    private sealed record RulesFile(
        [property: JsonPropertyName("payer")] string Payer,
        [property: JsonPropertyName("rules")] List<CoverageRule> Rules);
}
