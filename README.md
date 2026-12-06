# Prior Auth FHIR Sandbox

[![CI](https://github.com/FarooqTahir/prior-auth-fhir-sandbox/actions/workflows/ci.yml/badge.svg)](https://github.com/FarooqTahir/prior-auth-fhir-sandbox/actions/workflows/ci.yml)

A payer-side prior authorization API you can run on a laptop. It accepts HL7 Da Vinci PAS requests, applies a small coverage policy and answers with a PAS-style `ClaimResponse`. A CDS Hooks service in the style of Da Vinci CRD tells the ordering clinician up front which orders need authorization.

All data is synthetic. This is a learning and testing tool, not a certified PAS or CRD implementation.

![Sandbox viewer showing a CRD check and four prior authorization requests](docs/viewer.png)

## Why it exists

Under the CMS Interoperability and Prior Authorization Final Rule ([CMS-0057-F](https://www.cms.gov/newsroom/fact-sheets/cms-interoperability-and-prior-authorization-final-rule-cms-0057-f)), Medicare Advantage plans, Medicaid and CHIP programs and exchange plans must run a Prior Authorization API starting January 1, 2027. CMS points payers to the Da Vinci CRD, DTR and PAS implementation guides for it ([CMS standards list](https://www.cms.gov/interoperability/implementation-guides-and-standards/application-programming-interfaces-apis-and-relevant-standards-and-implementation-guides-igs)).

Teams building either side of that exchange need something to test against. This sandbox runs the core flow end to end in one small service so you can see how the pieces fit and point a client at it.

## How the flow works

```mermaid
flowchart LR
    EHR[Provider EHR] -- "order-sign hook" --> CRD[CRD service]
    CRD -- "cards: auth needed or not" --> EHR
    EHR -- "Claim/$submit (PAS Bundle)" --> PAS[PAS endpoint]
    PAS --> Rules[Coverage rules]
    Rules -- "A1 certified / A3 not certified" --> PAS
    Rules -- "A4 pended" --> Review[Clinical reviewer]
    Review --> Store[(Request store)]
    PAS --> Store
    EHR -- "Claim/$inquire" --> PAS
```

1. The EHR calls the CRD service when an order is signed. It answers with a card per order saying whether prior authorization is needed and what to attach.
2. The EHR submits a PAS request Bundle to `Claim/$submit`. Each item is decided by the rules and comes back with an X12 306 review action code: `A1` certified, `A3` not certified or `A4` pended.
3. Pended items wait for a reviewer. The viewer lets you play that role.
4. The EHR calls `Claim/$inquire` with the claim identifier and gets the current decision.

## Run it

You need the [.NET 10 SDK](https://dotnet.microsoft.com/download).

```bash
dotnet run --project src/PriorAuth.Api --urls http://localhost:5080
```

Then open http://localhost:5080 for the viewer. With Docker instead:

```bash
docker compose up --build
```

The viewer is then at http://localhost:8080.

## Try it with curl

```bash
# Ask CRD which draft orders need prior authorization
curl -s -X POST localhost:5080/cds-services/prior-auth-check \
  -H "Content-Type: application/json" \
  --data @src/PriorAuth.Api/wwwroot/samples/crd-order-sign.json

# Submit a request that meets the criteria (comes back A1 with an auth number)
curl -s -X POST 'localhost:5080/fhir/Claim/$submit' \
  -H "Content-Type: application/fhir+json" \
  --data @src/PriorAuth.Api/wwwroot/samples/approved-mri.json

# Submit one that always goes to clinical review (A4), then ask for its status
curl -s -X POST 'localhost:5080/fhir/Claim/$submit' \
  -H "Content-Type: application/fhir+json" \
  --data @src/PriorAuth.Api/wwwroot/samples/pended-knee-replacement.json
curl -s -X POST 'localhost:5080/fhir/Claim/$inquire' \
  -H "Content-Type: application/fhir+json" \
  --data @src/PriorAuth.Api/wwwroot/samples/inquire-knee-replacement.json
```

## Endpoints

| Method | Path | What it does |
| --- | --- | --- |
| GET | `/fhir/metadata` | CapabilityStatement listing `$submit` and `$inquire` |
| POST | `/fhir/Claim/$submit` | Takes a PAS request Bundle and returns a Bundle with a ClaimResponse |
| POST | `/fhir/Claim/$inquire` | Takes a Bundle with a Claim identifier and returns the latest ClaimResponse |
| GET | `/cds-services` | CDS Hooks discovery |
| POST | `/cds-services/prior-auth-check` | `order-sign` hook that returns one card per draft order |
| GET | `/api/requests` | Every request with its items, status and timeline (used by the viewer) |
| POST | `/api/requests/{id}/items/{sequence}/decision` | Approve or deny a pended item as a reviewer |
| GET | `/api/rules` | The coverage policy in use |

Bad input gets a FHIR `OperationOutcome` with a 400 status. An unknown claim on inquire gets a 404.

## Coverage policy

The policy lives in [`src/PriorAuth.Api/rules.json`](src/PriorAuth.Api/rules.json), one rule per service code. Each item is decided in this order:

1. Code not in the policy: pended for manual review.
2. Rule says no authorization needed: approved.
3. Required documentation missing from `Claim.supportingInfo`: pended, and the reason names what is missing.
4. Rule has no auto-approve diagnoses: pended for clinical review.
5. A claim diagnosis is on the auto-approve list: approved with an authorization number.
6. Otherwise: denied, and the reason lists the accepted diagnoses.

The sample policy covers a lumbar MRI, a CPAP device, a knee replacement and therapeutic exercise. Point `Rules:Path` at your own file to try other scenarios.

## Tests

```bash
dotnet test
```

23 tests cover the rules one by one, the PAS Bundle reader, and the full HTTP flow: approved, denied, mixed and pended requests, review and inquire, error responses and the CRD cards. The API tests start the real app on a free local port, so they exercise the same pipeline a client would.

## Project layout

```
src/PriorAuth.Api/
  Endpoints/   PAS, CRD and reviewer endpoints
  Fhir/        Bundle reader, ClaimResponse builder, JSON helpers
  Rules/       Coverage policy and decision logic
  Store/       In-memory request store with a timeline per request
  wwwroot/     Viewer and sample Bundles
tests/PriorAuth.Tests/
docs/decisions/
```

## Design decisions

- [0001: Read and write FHIR JSON directly instead of using a FHIR SDK](docs/decisions/0001-fhir-json-without-an-sdk.md)
- [0002: Keep requests in memory](docs/decisions/0002-in-memory-store.md)

## Limits

- No authorization on the endpoints. A real payer API sits behind SMART Backend Services or a similar OAuth flow.
- No DTR questionnaires and no X12 278 translation.
- Requests are checked for the elements the sandbox needs, not validated against every PAS profile rule.
- Requests live in memory and disappear on restart.

## License

[MIT](LICENSE)
