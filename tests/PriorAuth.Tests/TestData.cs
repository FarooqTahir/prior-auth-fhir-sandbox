using System.Text.Json.Nodes;

namespace PriorAuth.Tests;

internal static class TestData
{
    public static string RulesPath => Path.Combine(AppContext.BaseDirectory, "rules.json");

    public static string Sample(string name) => File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "samples", name));

    public static JsonNode SampleNode(string name) => JsonNode.Parse(Sample(name))!;

    /// <summary>Reads the X12 review action code (A1, A3, A4) for each item of a PAS response Bundle.</summary>
    public static string[] ReviewActionCodes(JsonNode responseBundle)
    {
        var claimResponse = responseBundle["entry"]![0]!["resource"]!;
        return claimResponse["item"]!.AsArray()
            .Select(item => item!["adjudication"]![0]!["extension"]![0]!["extension"]!.AsArray()
                .First(e => e!["url"]!.GetValue<string>() == "reviewActionCode")!
                ["valueCodeableConcept"]!["coding"]![0]!["code"]!.GetValue<string>())
            .ToArray();
    }

    public static JsonNode ClaimResponse(JsonNode responseBundle) => responseBundle["entry"]![0]!["resource"]!;
}
