using System.Net;
using System.Net.Http.Json;
using System.Text;
using System.Text.Json.Nodes;

namespace PriorAuth.Tests;

public class ApiTests
{
    private static StringContent Fhir(string json) => new(json, Encoding.UTF8, "application/fhir+json");

    private static async Task<JsonNode> PostSampleAsync(HttpClient client, string path, string sample, HttpStatusCode expected = HttpStatusCode.OK)
    {
        var response = await client.PostAsync(path, Fhir(TestData.Sample(sample)));
        Assert.Equal(expected, response.StatusCode);
        return JsonNode.Parse(await response.Content.ReadAsStringAsync())!;
    }

    [Fact]
    public async Task Metadata_lists_the_submit_and_inquire_operations()
    {
        await using var host = await SandboxHost.StartAsync();

        var body = JsonNode.Parse(await host.Client.GetStringAsync("/fhir/metadata"))!;

        Assert.Equal("CapabilityStatement", body["resourceType"]!.GetValue<string>());
        var operations = body["rest"]![0]!["resource"]![0]!["operation"]!.AsArray()
            .Select(o => o!["name"]!.GetValue<string>())
            .ToArray();
        Assert.Equal(new[] { "submit", "inquire" }, operations);
    }

    [Fact]
    public async Task Approved_request_returns_A1_and_an_authorization_number()
    {
        await using var host = await SandboxHost.StartAsync();

        var bundle = await PostSampleAsync(host.Client, "/fhir/Claim/$submit", "approved-mri.json");

        var claimResponse = TestData.ClaimResponse(bundle);
        Assert.Equal("complete", claimResponse["outcome"]!.GetValue<string>());
        Assert.StartsWith("PA-", claimResponse["preAuthRef"]!.GetValue<string>());
        Assert.Equal(new[] { "A1" }, TestData.ReviewActionCodes(bundle));
    }

    [Fact]
    public async Task Denied_request_returns_A3_without_an_authorization_number()
    {
        await using var host = await SandboxHost.StartAsync();

        var bundle = await PostSampleAsync(host.Client, "/fhir/Claim/$submit", "denied-cpap.json");

        var claimResponse = TestData.ClaimResponse(bundle);
        Assert.Null(claimResponse["preAuthRef"]);
        Assert.Equal(new[] { "A3" }, TestData.ReviewActionCodes(bundle));
    }

    [Fact]
    public async Task Mixed_request_pends_the_mri_and_approves_the_therapy()
    {
        await using var host = await SandboxHost.StartAsync();

        var bundle = await PostSampleAsync(host.Client, "/fhir/Claim/$submit", "mixed-two-items.json");

        Assert.Equal("queued", TestData.ClaimResponse(bundle)["outcome"]!.GetValue<string>());
        Assert.Equal(new[] { "A4", "A1" }, TestData.ReviewActionCodes(bundle));
    }

    [Fact]
    public async Task Pended_request_becomes_complete_after_review_and_inquire_shows_it()
    {
        await using var host = await SandboxHost.StartAsync();

        var submitted = await PostSampleAsync(host.Client, "/fhir/Claim/$submit", "pended-knee-replacement.json");
        Assert.Equal(new[] { "A4" }, TestData.ReviewActionCodes(submitted));
        var id = TestData.ClaimResponse(submitted)["id"]!.GetValue<string>();

        var review = await host.Client.PostAsJsonAsync($"/api/requests/{id}/items/1/decision", new { decision = "approve" });
        Assert.Equal(HttpStatusCode.OK, review.StatusCode);

        var inquired = await PostSampleAsync(host.Client, "/fhir/Claim/$inquire", "inquire-knee-replacement.json");
        var claimResponse = TestData.ClaimResponse(inquired);
        Assert.Equal("complete", claimResponse["outcome"]!.GetValue<string>());
        Assert.Equal(new[] { "A1" }, TestData.ReviewActionCodes(inquired));

        var summary = JsonNode.Parse(await host.Client.GetStringAsync($"/api/requests/{id}"))!;
        Assert.Equal("Approved", summary["status"]!.GetValue<string>());
        Assert.NotNull(summary["decisionSeconds"]);
    }

    [Fact]
    public async Task Final_decision_is_the_last_event_on_the_timeline()
    {
        await using var host = await SandboxHost.StartAsync();
        var submitted = await PostSampleAsync(host.Client, "/fhir/Claim/$submit", "denied-cpap.json");
        var id = TestData.ClaimResponse(submitted)["id"]!.GetValue<string>();

        var summary = JsonNode.Parse(await host.Client.GetStringAsync($"/api/requests/{id}"))!;

        var events = summary["events"]!.AsArray().Select(e => e!["text"]!.GetValue<string>()).ToArray();
        Assert.Equal("Final decision: Denied", events[^1]);
        Assert.Equal(3, events.Length);
    }

    [Fact]
    public async Task Reviewing_an_item_twice_is_a_conflict()
    {
        await using var host = await SandboxHost.StartAsync();
        var submitted = await PostSampleAsync(host.Client, "/fhir/Claim/$submit", "approved-mri.json");
        var id = TestData.ClaimResponse(submitted)["id"]!.GetValue<string>();

        var review = await host.Client.PostAsJsonAsync($"/api/requests/{id}/items/1/decision", new { decision = "deny" });

        Assert.Equal(HttpStatusCode.Conflict, review.StatusCode);
    }

    [Fact]
    public async Task Invalid_bundle_returns_an_OperationOutcome()
    {
        await using var host = await SandboxHost.StartAsync();

        var response = await host.Client.PostAsync("/fhir/Claim/$submit", Fhir("{\"resourceType\":\"Patient\"}"));

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        Assert.Equal("application/fhir+json", response.Content.Headers.ContentType!.MediaType);
        var outcome = JsonNode.Parse(await response.Content.ReadAsStringAsync())!;
        Assert.Equal("OperationOutcome", outcome["resourceType"]!.GetValue<string>());
    }

    [Fact]
    public async Task Inquire_for_an_unknown_claim_returns_404()
    {
        await using var host = await SandboxHost.StartAsync();

        await PostSampleAsync(host.Client, "/fhir/Claim/$inquire", "inquire-knee-replacement.json", HttpStatusCode.NotFound);
    }

    [Fact]
    public async Task Crd_order_sign_flags_the_mri_and_clears_the_therapy()
    {
        await using var host = await SandboxHost.StartAsync();

        var response = await host.Client.PostAsync(
            "/cds-services/prior-auth-check",
            new StringContent(TestData.Sample("crd-order-sign.json"), Encoding.UTF8, "application/json"));

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var cards = JsonNode.Parse(await response.Content.ReadAsStringAsync())!["cards"]!.AsArray();
        Assert.Equal(2, cards.Count);
        Assert.Equal("warning", cards[0]!["indicator"]!.GetValue<string>());
        Assert.Contains("Prior authorization required", cards[0]!["summary"]!.GetValue<string>());
        Assert.Equal("info", cards[1]!["indicator"]!.GetValue<string>());
    }

    [Fact]
    public async Task Crd_discovery_lists_the_order_sign_service()
    {
        await using var host = await SandboxHost.StartAsync();

        var body = JsonNode.Parse(await host.Client.GetStringAsync("/cds-services"))!;

        Assert.Equal("order-sign", body["services"]![0]!["hook"]!.GetValue<string>());
    }
}
