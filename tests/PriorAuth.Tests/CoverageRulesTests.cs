using PriorAuth.Api.Rules;

namespace PriorAuth.Tests;

public class CoverageRulesTests
{
    private readonly CoverageRules _rules = CoverageRules.Load(TestData.RulesPath);

    [Fact]
    public void Approves_when_documents_are_attached_and_diagnosis_matches()
    {
        var result = _rules.Evaluate("72148", ["M54.16"], ["conservative-therapy-6-weeks"]);

        Assert.Equal(Decision.Approved, result.Decision);
        Assert.Contains("M54.16", result.Reason);
    }

    [Fact]
    public void Pends_and_names_the_missing_documents()
    {
        var result = _rules.Evaluate("72148", ["M54.16"], []);

        Assert.Equal(Decision.Pended, result.Decision);
        Assert.Contains("conservative-therapy-6-weeks", result.Reason);
    }

    [Fact]
    public void Denies_when_the_diagnosis_is_not_covered()
    {
        var result = _rules.Evaluate("E0601", ["R06.83"], ["sleep-study"]);

        Assert.Equal(Decision.Denied, result.Decision);
        Assert.Contains("G47.33", result.Reason);
    }

    [Fact]
    public void Approves_services_that_need_no_prior_authorization()
    {
        var result = _rules.Evaluate("97110", [], []);

        Assert.Equal(Decision.Approved, result.Decision);
    }

    [Fact]
    public void Pends_codes_that_are_not_in_the_policy()
    {
        var result = _rules.Evaluate("99999", ["M54.16"], []);

        Assert.Equal(Decision.Pended, result.Decision);
        Assert.Null(result.Display);
    }

    [Fact]
    public void Sends_services_without_an_auto_approve_list_to_clinical_review()
    {
        var result = _rules.Evaluate("27447", ["M17.11"], ["knee-imaging", "conservative-therapy-12-weeks"]);

        Assert.Equal(Decision.Pended, result.Decision);
        Assert.Contains("clinical review", result.Reason);
    }

    [Fact]
    public void Matches_codes_without_regard_to_case()
    {
        var result = _rules.Evaluate("e0601", ["g47.33"], ["SLEEP-STUDY"]);

        Assert.Equal(Decision.Approved, result.Decision);
    }
}
