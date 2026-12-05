using System.Text.Json.Nodes;
using PriorAuth.Api.Fhir;

namespace PriorAuth.Tests;

public class PasBundleReaderTests
{
    [Fact]
    public void Reads_items_diagnoses_documents_and_payer_from_a_sample()
    {
        var result = PasBundleReader.ReadSubmit(TestData.SampleNode("mixed-two-items.json"));

        Assert.True(result.Ok);
        var submission = result.Value!;
        Assert.Equal("PA-DEMO-004", submission.ClaimIdentifier);
        Assert.Equal("Daniel Kim", submission.PatientName);
        Assert.Equal("Sandbox Health Plan", submission.PayerName);
        Assert.Equal(2, submission.Items.Count);
        Assert.Equal("97110", submission.Items[1].Code);
        Assert.Equal("M51.16", Assert.Single(submission.Diagnoses));
        Assert.Empty(submission.Documentation);
    }

    [Fact]
    public void Rejects_a_claim_that_is_not_a_preauthorization()
    {
        var bundle = TestData.SampleNode("approved-mri.json");
        bundle["entry"]![0]!["resource"]!["use"] = "claim";

        var result = PasBundleReader.ReadSubmit(bundle);

        Assert.False(result.Ok);
        Assert.Contains("preauthorization", Assert.Single(result.Errors));
    }

    [Fact]
    public void Rejects_a_body_that_is_not_a_bundle()
    {
        var result = PasBundleReader.ReadSubmit(new JsonObject { ["resourceType"] = "Claim" });

        Assert.False(result.Ok);
        Assert.Contains("Bundle", Assert.Single(result.Errors));
    }

    [Fact]
    public void Rejects_a_claim_whose_patient_is_not_in_the_bundle()
    {
        var bundle = TestData.SampleNode("approved-mri.json");
        bundle["entry"]![0]!["resource"]!["patient"]!["reference"] = "Patient/missing";

        var result = PasBundleReader.ReadSubmit(bundle);

        Assert.False(result.Ok);
        Assert.Contains("Patient", Assert.Single(result.Errors));
    }

    [Fact]
    public void Reads_the_claim_identifier_from_an_inquire_bundle()
    {
        var result = PasBundleReader.ReadInquire(TestData.SampleNode("inquire-knee-replacement.json"));

        Assert.True(result.Ok);
        Assert.Equal("PA-DEMO-002", result.Value);
    }
}
