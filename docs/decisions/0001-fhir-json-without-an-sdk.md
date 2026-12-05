# 0001: Read and write FHIR JSON directly instead of using a FHIR SDK

Status: accepted

## Context

The sandbox reads about a dozen elements from a PAS request Bundle: the Claim, its Patient and Coverage, the items, the diagnoses and the supporting documentation codes. It writes one ClaimResponse with a PAS review action extension per item.

The Firely .NET SDK would give typed models and profile validation. It would also add several packages, a larger model to learn and a slower start for anyone reading the code for the first time.

## Decision

Parse requests with `System.Text.Json.Nodes` and a few helpers in `Fhir/FhirJson.cs`. Read only the elements the decision needs and build the response as a `JsonObject`.

## Consequences

- The service has no third-party runtime dependencies and every FHIR element it touches is visible in two short files.
- The reader returns clear errors for the problems it checks: wrong resource type, wrong `Claim.use`, a missing identifier, unresolved Patient or Coverage references and items without codes.
- It does not validate against the full PAS profiles. A Bundle that is valid JSON but breaks a profile rule the sandbox does not check will still be processed.
- A production payer API should use the Firely SDK or another validator and run requests through the PAS profiles before deciding them.
