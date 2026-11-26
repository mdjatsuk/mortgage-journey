# Mortgage Journey API

A .NET 9 ASP.NET Core prototype for a mortgage application journey. Business rules, calculations, offer generation, recommendation, and scenario simulation are deterministic C# services over in-memory application state.

> All bank offers, rates and rules in this prototype are simulated and do not represent real financial offers.

## Architecture

The backend is organized as a feature-based modular monolith. Production code
is grouped under `MortgageJourney.Api/Features` for Authentication,
Applications, Scenarios, MortgageOffers, Documents, and Copilot. Stable HTTP
contracts and cross-feature validation are under `MortgageJourney.Api/Shared`,
while composition is under `MortgageJourney.Api/Infrastructure`.

Tests use the same discoverable module folders under `MortgageJourney.Api.Tests`.
See [docs/architecture.md](docs/architecture.md) for responsibilities,
dependencies, security boundaries, and the active React/Vite integration model.

`ApplicationStore` is an in-memory store. Data is lost when the API process stops; this prototype does not use a database or persistent storage. The React frontend preserves navigation across a page refresh while the API is still running, but cannot recover data after a backend restart.

## Run the backend

From the repository root:

```powershell
dotnet run --project .\MortgageJourney.Api\MortgageJourney.Api.csproj --launch-profile http
```

The `http` launch profile runs in Development on `http://localhost:5044`.

- Scalar UI: <http://localhost:5044/scalar/v1>
- OpenAPI document: <http://localhost:5044/openapi/v1.json>

Scalar and the OpenAPI document are exposed in Development. The Development CORS policy allows the configured frontend origin `http://localhost:3000`. Override it with the `FrontendCors__AllowedOrigins__0` environment variable. CORS is not enabled by this development policy in Production.

## Application flow

1. Create an application with `POST /api/applications`.
2. Update personal information, employment, financial information, and property through the corresponding `PUT` endpoints.
3. Check missing fields and business validation.
4. Generate simulated offers with `POST /api/applications/{id}/offers`.
5. Retrieve offer comparison data and optionally view the deterministic recommendation.
6. Optionally test changes with `POST /api/applications/{id}/simulate`. Simulation applies overrides to temporary scenario data and does not mutate the stored application.
7. Select an eligible offer from the current offer set with `PUT /api/applications/{id}/selected-offer`.
8. Review the current application, offers, selected offer, validation, and advisory document warnings with `GET /api/applications/{id}/review`.
9. Submit with `POST /api/applications/{id}/submit`, explicitly confirming the action and acknowledging any current document warnings. Submission is simulated only.

### Application state contract

Create returns `201 Created` with a `Location` header. Create, get, and section-update responses use the same `ApplicationResponse` JSON shape. GET and successful PUT requests return `200 OK`; successful action POSTs return `200 OK`.

`status` is serialized as a string and has these active values:

- `Draft`: required data is absent or invalid.
- `ReadyForOffers`: the application is valid, but has no current generated offer set.
- `OffersGenerated`: offers exist for the current application data; a recommendation may be available.
- `Submitted`: terminal in this prototype; section updates, offer selection/regeneration, document upload, and document analysis return `409 Conflict`.

Offer selection is stored independently as `selectedOfferId` and `selectedOffer` in application responses; it does not change the application status. A recommendation remains advisory and is never automatically selected. Updating any section invalidates existing offers, the recommendation, and the selected offer. Regenerating offers also clears the selection. The application summary and review expose the selected offer when it belongs to the current offer set.

`currentStep` is a deterministic **navigation hint**, not a saved tab or user cursor. It is derived from validation issues and lifecycle state. Possible values are `personal-info`, `employment`, `financial-info`, `property`, `offers`, `comparison`, `recommendation`, and `review`. Completion percentage counts the 13 required fields that are present and valid; optional invalid values still make the application invalid and direct `currentStep` back to their section. `GET /api/applications/{id}/missing-fields` lists absent fields, while `isComplete` is true only when the full application passes validation.

`UiAction` is currently deterministic Copilot guidance, not a standalone HTTP endpoint contract. The enum includes future-facing actions; only behavior implemented by the current progress service should be treated as active.

Example create request and response:

```http
POST /api/applications
```

```http
HTTP/1.1 201 Created
Location: /api/applications/6fef0f1c-83b2-4f6f-8f39-e63f7062c572
```

```json
{
  "id": "6fef0f1c-83b2-4f6f-8f39-e63f7062c572",
  "currentStep": "personal-info",
  "status": "Draft",
  "personalInfo": {
    "firstName": null,
    "lastName": null,
    "birthDate": null,
    "email": null,
    "phone": null,
    "maritalStatus": null,
    "dependants": null
  },
  "employmentInfo": {
    "employmentType": null,
    "monthlyNetIncome": null,
    "otherMonthlyIncome": null
  },
  "financialInfo": {
    "existingLoanPayments": null,
    "creditCardLimits": null
  },
  "propertyInfo": {
    "propertyType": null,
    "location": null,
    "propertyPrice": null,
    "downPayment": null
  },
  "offers": [],
  "recommendation": null,
  "loanPeriodYears": null,
  "selectedOfferId": null,
  "selectedOffer": null,
  "submittedAt": null
}
```

Example section update; successful PUT returns the same `ApplicationResponse` shape as create/get:

```http
PUT /api/applications/6fef0f1c-83b2-4f6f-8f39-e63f7062c572/personal-info
Content-Type: application/json

{
  "firstName": "Taylor",
  "lastName": "Example",
  "birthDate": "1990-01-01",
  "email": "taylor@example.com",
  "phone": "55512345",
  "maritalStatus": "single",
  "dependants": 0
}
```

## Calculations, offers, and recommendations

The calculation service derives loan amount as property price minus down payment, then calculates annuity payments, total repayment, and total interest. It handles zero interest separately and uses decimal arithmetic.

Three `IBankAdapter` implementations generate simulated offers from shared application data and a configurable reference rate (`MockOffers:ReferenceRate`, default `3.5`). Mock margins, maximum terms, and minimum down-payment ratios differ by simulated bank; these are prototype parameters only, not bank policies.

Recommendations are deterministic and exclude ineligible offers. Eligible offers are scored using total interest rate (40%), monthly payment (30%), and total repayment (30%). The recommendation and its reason codes are stored on the application. The guest frontend uses the same scoring formula. Authenticated offers additionally carry the shared backend stress-DSTI/LTV affordability assessment. Changing confirmed income invalidates prior offers and recomputes eligibility; the monthly payment only changes when the rate, principal or term changes.

## API endpoints

| Method | Endpoint | Purpose |
|---|---|---|
| `POST` | `/api/applications` | Create a draft application (`201 Created`) |
| `GET` | `/api/applications/{id}` | Get application state |
| `GET` | `/api/applications/{id}/review` | Get application readiness, current offer choice, validation, and advisory document warnings |
| `PUT` | `/api/applications/{id}/personal-info` | Update personal information |
| `PUT` | `/api/applications/{id}/employment` | Update employment information |
| `PUT` | `/api/applications/{id}/financial-info` | Update financial information |
| `PUT` | `/api/applications/{id}/property` | Update property information |
| `GET` | `/api/applications/{id}/missing-fields` | List required fields still missing |
| `GET` | `/api/applications/{id}/validation` | Run business validation |
| `POST` | `/api/applications/{id}/offers` | Generate simulated bank offers |
| `GET` | `/api/applications/{id}/offers` | Retrieve offers for comparison (`409` until offers exist) |
| `PUT` | `/api/applications/{id}/selected-offer` | Select an eligible offer from the current generated set |
| `GET` | `/api/applications/{id}/recommendation` | Retrieve or calculate a deterministic recommendation; after submission only an existing recommendation is returned |
| `GET` | `/api/applications/{id}/summary` | Retrieve relevant application, offer, and recommendation data |
| `POST` | `/api/applications/{id}/simulate` | Simulate a scenario without changing stored application data, including after submission |
| `POST` | `/api/applications/{id}/submit` | Explicitly confirm a ready application for simulated submission |
| `POST` | `/api/dev/sample-application` | Create a populated sample; Development only |

### Error contract

All API errors use `{ "code": "...", "message": "...", "issues": [...] }`. `issues` is an array of `{ "code", "field", "message" }`; it is empty when the failure is not tied to one or more fields.

| HTTP status | Meaning | Example codes |
|---|---|---|
| `400 Bad Request` | Malformed JSON, transport/model-binding error, missing confirmation, or missing document-warning acknowledgment | `INVALID_REQUEST`, `SUBMISSION_CONFIRMATION_REQUIRED`, `DOCUMENT_WARNINGS_ACKNOWLEDGEMENT_REQUIRED` |
| `404 Not Found` | Application ID does not exist | `APPLICATION_NOT_FOUND` |
| `409 Conflict` | Current lifecycle state or prerequisite prevents the operation | `INVALID_SUBMISSION_STATE`, `OFFERS_UNAVAILABLE`, `OFFER_SELECTION_REQUIRED` |
| `422 Unprocessable Entity` | Business validation, incomplete data, invalid scenario, or ineligible offer selection | `VALIDATION_FAILED`, `APPLICATION_INCOMPLETE`, `INVALID_SIMULATION`, `OFFER_NOT_SELECTABLE` |

Example business-validation response:

```json
{
  "code": "VALIDATION_FAILED",
  "message": "Section data failed validation.",
  "issues": [
    {
      "code": "INVALID_EMAIL",
      "field": "personalInfo.email",
      "message": "A valid email address is required."
    }
  ]
}
```

An update after submission returns `409 Conflict` with code `INVALID_SUBMISSION_STATE`. The state remains unchanged.

### Application review and simulated submission

Review readiness is determined by backend validation. Submission requires a complete and valid application, a current generated offer set, an explicitly selected eligible offer, and `confirmed: true`. Calling the recommendation endpoint is optional and does not select an offer. If review contains document warnings, submission also requires `acknowledgeDocumentWarnings: true`. Document findings remain advisory: they do not block submission, change application data, or constitute bank verification. Review labels analysis as potentially stale when the compared applicant name or income has changed since analysis; stale findings are replaced by a warning to review them manually.

In Scalar, first complete the mock authentication flow described below and authorize with the resulting Bearer token. Create an application, then send these exact example bodies to the corresponding update endpoints (replace `{id}` with the returned application ID):

```json
{
  "firstName": "Jane",
  "lastName": "Doe",
  "birthDate": "1990-01-01",
  "email": "jane@example.test",
  "phone": "55512345",
  "maritalStatus": "single",
  "dependants": 0
}
```

Use that body with `PUT /api/applications/{id}/personal-info`, then complete the remaining required sections:

```json
{
  "employmentType": "Employed",
  "monthlyNetIncome": 3500,
  "otherMonthlyIncome": 0
}
```

```json
{
  "existingLoanPayments": 200,
  "creditCardLimits": 0
}
```

```json
{
  "propertyType": "Apartment",
  "location": "Tallinn",
  "propertyPrice": 200000,
  "downPayment": 40000
}
```

Then follow this sequence:

1. `POST /api/applications/{id}/offers` to generate indicative simulated offers.
2. Copy an eligible offer's `id` from the response. Choose the offer explicitly; it may differ from the recommendation.
3. `PUT /api/applications/{id}/selected-offer`:

   ```json
   { "offerId": "00000000-0000-0000-0000-000000000000" }
   ```

4. `GET /api/applications/{id}/review`. Confirm `canSubmit` is true, inspect `blockingIssues`, and review any warnings. This endpoint does not generate offers or calculate a recommendation.
5. `POST /api/applications/{id}/submit`:

   ```json
   {
     "confirmed": true,
     "acknowledgeDocumentWarnings": false
   }
   ```

   Keep `acknowledgeDocumentWarnings` false when review has no document warnings. If there are warnings, inspect them and resend with it set to `true`. A successful response includes the selected simulated offer, `Submitted` status, submission time, and an explicit simulated-submission message.

Submission is not a real bank application, a binding offer, or a loan approval. The process is in-memory and is lost when the API process stops.

## Mortgage Copilot and guidance

`POST /api/copilot/interactions` accepts a capability name, a message, an optional language, and at most one context ID (`scenarioId` or `applicationId`). The existing `IMortgageCopilotOrchestrator` routes only explicitly allow-listed capabilities and returns a structured response with text, UI actions, and optional application progress. `mortgage.guidance` uses the Mortgage Guidance Agent and the OpenAI Responses API; `knowledge.lookup` remains a deterministic lookup through `IKnowledgeService`. `application.progress` adapts the existing `ICopilotService` placeholder and requires its authenticated, server-verified application context.

Application-specific Mortgage Guidance requires a valid JWT and an `applicationId` owned by the authenticated subject. The ID in the request selects context only; the owner is always derived from the validated JWT. Missing or foreign applications return an opaque `404`, and an unauthenticated request with an application ID returns `401`. Supplying both context IDs is rejected. Without an application context, authenticated general guidance remains available.

The Guidance Agent can call only these server-executed, read-only tools:

- `get_mortgage_scenario`
- `get_scenario_offers`
- `get_affordability_assessments`
- `search_mortgage_knowledge`
- `get_application_overview`
- `get_application_offers`
- `get_application_review`
- `get_application_document_analyses`

Tools are context-specific: scenario requests expose the scenario and knowledge tools; application requests expose the application and knowledge tools; general requests expose only knowledge lookup. Scenario details, indicative offers, affordability assessments, application ownership, offers, review readiness, and saved document analyses come from existing backend services and stores. Application tools are read-only, owner-checked again at execution, and take no model-supplied application or document identifiers. Document results are limited to the latest ten saved analyses and omit raw document text and source evidence. Current review warnings identify discrepancies and stale analysis conservatively.

The model cannot generate offers, change scenario or application inputs, calculate or score loans, select an offer, authorize users, or submit applications. Review readiness is a deterministic backend result and means readiness for simulated submission only; it does not imply bank approval. Document Intelligence remains advisory and its extraction is not verified evidence. Guest what-if simulations are computed by deterministic backend services without mutating the stored baseline.

### Configure OpenAI

The API reads the key from `MortgageGuidance:ApiKey` (preferred) or the `OPENAI_API_KEY` configuration/environment variable. The model defaults to `gpt-5-mini`; override it with `MORTGAGE_GUIDANCE_MODEL`. From the repository root, configure a local development secret without adding it to source control:

```powershell
dotnet user-secrets set "MortgageGuidance:ApiKey" "YOUR_OPENAI_API_KEY" --project .\MortgageJourney.Api\MortgageJourney.Api.csproj
```

Optionally set a different model:

```powershell
dotnet user-secrets set "MORTGAGE_GUIDANCE_MODEL" "gpt-5-mini" --project .\MortgageJourney.Api\MortgageJourney.Api.csproj
```

The key is used only by the server-side provider client and is not part of the interaction request. Automated tests use mocked model clients and do not make live OpenAI calls.

### Manually test in Scalar

Start the API in Development and open <http://localhost:5044/scalar/v1>. First create a scenario with `POST /api/scenarios`, then copy its returned `id`. Use the following request with `POST /api/copilot/interactions` (replace the UUID with that ID):

```json
{
  "capability": "mortgage.guidance",
  "message": "Explain the affordability assessment and compare my indicative offers.",
  "language": "en",
  "scenarioId": "00000000-0000-0000-0000-000000000000"
}
```

To ask a general mortgage question without scenario data, omit `scenarioId`; only the mortgage knowledge lookup tool will be available. A valid API key and model access are needed for live guidance responses. Offers and affordability results are indicative simulations, not loan approvals.

For authenticated application guidance, complete the simulated Smart-ID login described below, apply the returned bearer token in Scalar, and create or convert an application owned by that user. Then pass its ID as the sole context:

```json
{
  "capability": "mortgage.guidance",
  "message": "Kas minu laenutaotlus on esitamiseks valmis?",
  "language": "et",
  "applicationId": "00000000-0000-0000-0000-000000000000"
}
```

The response keeps the existing interaction shape (`requestId`, `capability`, `audience`, `message`, `actions`, `missingFields`, and `progress`). The agent grounds application answers in the server's current application overview, simulated offers, deterministic review, and saved document-analysis metadata/findings; it does not modify the application. To ask about a saved document warning, use for example `"Explain the warnings in my saved document analyses."` with the same authenticated application context. Submission still requires the separate review and explicit confirmation endpoints; the Copilot cannot submit on the user's behalf.

## Simulated Smart-ID authentication and application ownership

The application API requires a valid JWT bearer token. The guest mortgage comparison endpoints under `/api/scenarios` and guest `knowledge.lookup` / `mortgage.guidance` interactions remain anonymous. This development mock is **simulated authentication only**: it does not contact Smart-ID or verify a real identity. Mock login endpoints return 404 outside Development and Test environments. Do not use this flow or its signing key for real users or production.

In Development, the backend automatically supplies missing JWT issuer and audience settings and generates a cryptographically random, process-local signing key. No manual JWT configuration is required for a local demo. Tokens signed with the generated key expire on backend restart (application data is also in memory). Explicit configuration takes precedence; Production and Test still require their configured JWT settings.

Optionally, configure persistent local JWT settings with .NET User Secrets from the repository root. Use a private random signing secret of at least 32 bytes; do not commit it:

```powershell
dotnet user-secrets set "Authentication:Jwt:Issuer" "mortgage-journey-local" --project .\MortgageJourney.Api\MortgageJourney.Api.csproj
dotnet user-secrets set "Authentication:Jwt:Audience" "mortgage-journey-api" --project .\MortgageJourney.Api\MortgageJourney.Api.csproj
dotnet user-secrets set "Authentication:Jwt:SigningKey" "<private-random-secret-at-least-32-bytes>" --project .\MortgageJourney.Api\MortgageJourney.Api.csproj
```

Access tokens expire after 15 minutes by default. The mock provides two fictional development users: `test-user-a` and `test-user-b`. In Scalar at <http://localhost:5044/scalar/v1>, use this body for `POST /api/auth/mock-smart-id/start`:

```json
{
  "userId": "test-user-a"
}
```

Copy `challengeId` from the response, then use it in `POST /api/auth/mock-smart-id/confirm`:

```json
{
  "challengeId": "00000000-0000-0000-0000-000000000000"
}
```

The returned token response explicitly labels the login as simulated. In Scalar, open the Bearer authorization prompt, paste the `accessToken` returned from confirm, and apply it; Scalar sends `Authorization: Bearer {accessToken}` on protected operations. `GET /api/auth/me` returns the authenticated mock user.

To verify ownership isolation in Scalar:

1. Start and confirm a login for `test-user-a`, then apply User A's bearer token.
2. Call `POST /api/applications` and copy the returned application ID.
3. Start and confirm a separate login for `test-user-b`, apply User B's token, and call `GET /api/applications/{id}` with User A's ID. It returns `404 Not Found`, the same as an unknown application.
4. Apply User A's token again and repeat the GET; it returns `200 OK`.

The same owner check applies to updates, offers, recommendations, simulations, summaries, validation, progress, and submission. The development sample-application endpoint is also authenticated and assigns the sample to the current token subject.

JWT signature, issuer, audience, and expiration are validated server-side. The mock challenges are short-lived, single-use, held in server memory, and rate-limited. This prototype uses in-memory application storage and development identities; it is not a production identity or persistence solution.

## Continue a guest scenario as an application

The guest comparison flow remains available without signing in. A successful `POST /api/scenarios` response now includes a one-time `conversionToken`. The token is a random secret returned only in that creation response; the server stores its SHA-256 hash. It is not included by scenario GET/update responses or Copilot tools. Keep it private and do not put it in logs or share it.

To continue the journey in Scalar:

1. Create a guest scenario with `POST /api/scenarios`:

   ```json
   {
     "propertyPrice": 250000,
     "downPayment": 50000,
     "loanPeriodYears": 25,
     "monthlyNetIncome": 3500,
     "existingLoanPayments": 200,
     "otherMonthlyIncome": 0
   }
   ```

   Save both `id` and `conversionToken` from the `201 Created` response. The token is the proof needed to transfer this particular guest scenario; the scenario ID alone is not sufficient.

2. Complete simulated Smart-ID login using the `POST /api/auth/mock-smart-id/start` and `/confirm` requests above, then apply the returned bearer token in Scalar.

3. Convert the scenario using authenticated `POST /api/applications/from-scenario`:

   ```json
   {
     "scenarioId": "SCENARIO-UUID-FROM-CREATE",
     "conversionToken": "CONVERSION-TOKEN-FROM-CREATE"
   }
   ```

   The endpoint returns `201 Created` with the normal `ApplicationResponse`, including `loanPeriodYears`. The owner is taken only from the validated JWT subject; there is no owner ID in the request. A successful conversion consumes the token atomically, so repeating it (including with another user's token) returns `409 SCENARIO_ALREADY_CONVERTED`. Invalid tokens return `400`, and unknown scenarios return `404`.

   The response uses the same shape as other application create/get responses: `id`, `currentStep`, `status`, `personalInfo`, `employmentInfo`, `financialInfo`, `propertyInfo`, `offers`, and `recommendation`, with the selected `loanPeriodYears` added at the root. In the initial response, missing personal fields and the incomplete application data are `null`, generated `offers` is empty, and no recommendation is present.

The conversion copies only property price, down payment, selected loan period, net and other monthly income, and existing loan payments. Personal identity, employment type, and property location remain unset, so the application stays incomplete (`Draft`) until the user provides the missing information. Existing application validation and lifecycle rules continue to apply. Guest offers and recommendations are not copied, no offers are generated automatically, and conversion does not submit an application. Future edits to the guest scenario do not change the created application.

Applications created from a scenario use that selected loan period when generating application offers and simulations. Applications without a selected term retain the existing bank-adapter default behavior.

The scenario token and conversion state, like scenarios and applications, are held only in process memory. They are lost on restart and are not a substitute for durable storage, a production identity provider, or a production-grade transfer workflow. Authentication in this flow remains simulated and development-only.

## Document intelligence (Step 9)

Document endpoints require the application owner's bearer token. The MVP accepts text-based PDF (`application/pdf`) and UTF-8 TXT (`text/plain`) files in a multipart field named `file`, with a 5 MB file limit. PDF content must have a valid PDF signature and extractable text; scanned/image-only PDFs are rejected because OCR is not implemented. File extensions and client filenames are not used to decide document type or stored as metadata.

Scalar endpoints:

- `POST /api/applications/{applicationId}/documents` — upload and extract text, returning a server-generated `documentId` with `processingStatus: "pending_analysis"`.
- `GET /api/applications/{applicationId}/documents` — list metadata.
- `GET /api/applications/{applicationId}/documents/{documentId}` — get metadata and any completed analysis.
- `POST /api/applications/{applicationId}/documents/{documentId}/analyze` — request structured AI extraction and deterministic comparison.

For upload in Scalar, authorize with a simulated JWT, select `multipart/form-data`, and add a `file` part. Use only synthetic documents in development, for example:

```text
Payslip
Employee: Jane Doe
Employer: Example Research Ltd
Period: May 2026
Net income: 3500 EUR monthly
```

The analysis response has this shape (values/evidence depend on the synthetic document):

```json
{
  "documentId": "00000000-0000-0000-0000-000000000000",
  "documentType": "payslip",
  "analysisStatus": "completed",
  "extractedFields": {
    "employeeName": {
      "value": "Jane Doe",
      "sourceEvidence": "Employee: Jane Doe",
      "isReliable": true
    },
    "employerName": {
      "value": "Example Research Ltd",
      "sourceEvidence": "Employer: Example Research Ltd",
      "isReliable": true
    },
    "documentPeriod": {
      "value": "May 2026",
      "sourceEvidence": "Period: May 2026",
      "isReliable": true
    },
    "netIncome": {
      "amount": 3500,
      "currency": "EUR",
      "period": "monthly",
      "sourceEvidence": "Net income: 3500 EUR monthly",
      "isReliable": true
    }
  },
  "comparisonResults": [
    {
      "fieldPath": "employmentInfo.monthlyNetIncome",
      "status": "match",
      "applicationValue": "3500",
      "documentValue": "3500",
      "explanation": "Monthly EUR amounts match."
    }
  ],
  "suggestedChanges": [],
  "warnings": [
    "AI-extracted information is not verified evidence and does not represent a bank decision."
  ]
}
```

The Document Intelligence Agent uses the existing `MortgageGuidance:ApiKey`/`OPENAI_API_KEY` and configurable `MORTGAGE_GUIDANCE_MODEL` settings. Provider response storage is disabled. The extracted document text is sent to the configured OpenAI provider for analysis; use synthetic documents only and do not upload real borrower documents or identity data. Analysis is structured and validated server-side; any evidence not found in the extracted text is removed and its field is marked unreliable. Income comparisons are made only for reliable monthly EUR values; weekly and annual amounts are never treated as monthly. Suggestions are informational only. No analysis automatically edits application state; users must review suggestions and use the existing validated application update endpoints themselves.

Documents are tied to one application and all document routes perform server-side ownership checks; another user's document appears as `404 Not Found`. Original file bytes are processed in memory and discarded after text extraction. Extracted text is temporarily retained in memory for at most 15 minutes until analysis; it is cleared after analysis or failure. Only metadata and analysis results remain in the in-memory store. All document state is lost when the API process stops. This academic feature does not verify document authenticity, make lending decisions, use OCR, or provide durable/production document storage. Automated tests use a synthetic fake model client and never call OpenAI.

## Build and test

```powershell
dotnet build .\MortgageJourney.Api\MortgageJourney.Api.csproj
dotnet test .\MortgageJourney.Api.Tests\MortgageJourney.Api.Tests.csproj
```

## Repeatable HTTP end-to-end tests

Use the PowerShell runner to exercise the local Development API with fresh synthetic users and a unique application. It checks the actual JSON/HTTP responses for mock authentication, required application sections, validation, simulated offers and calculations, recommendation, explicit offer selection, review readiness, document upload/ownership, and simulated submission. It does not modify any pre-existing application.

From the repository root:

```powershell
# Standard mode: deterministic HTTP checks only; no OpenAI key or live model calls.
.\scripts\run-e2e.ps1

# Start the API only if the Development OpenAPI endpoint is not already available.
.\scripts\run-e2e.ps1 -StartApi

# Also run the xUnit suite explicitly; this is not enabled by default.
.\scripts\run-e2e.ps1 -StartApi -RunDotNetTests
```

The runner first checks `http://localhost:5044/openapi/v1.json`. `-StartApi` launches the API DLL in Development only when the endpoint is unavailable and the port is not already occupied. It never terminates an API it did not start. A bounded startup timeout can be changed with `-StartupTimeoutSeconds`; `-BaseUrl` selects a different local API URL. If startup is not requested, start the API separately with the backend command above.

Standard mode does not call Document Intelligence or Mortgage Guidance because both use the live configured provider in the HTTP API. It still verifies document metadata, ownership, unsupported-format rejection, and that analysis of an unknown document returns 404 before model processing. Live document extraction and all free-form Guidance checks are explicitly reported as `SKIP`.

### Live AI mode (explicit opt-in)

Live mode sends only the synthetic data below to the already configured API provider. It never prompts for or prints a key. The runner checks the usual local configuration sources (`OPENAI_API_KEY`, `MortgageGuidance__ApiKey`, and this project's .NET User Secrets) and skips live checks with a recorded reason if no key is present.

```powershell
.\scripts\run-e2e.ps1 -LiveAi

# Or let the runner start its own local Development API if needed.
.\scripts\run-e2e.ps1 -LiveAi -StartApi
```

The live run makes two bounded document-analysis requests and a small fixed number of Mortgage Guidance interactions. It independently analyzes a synthetic Estonian `PALGATÕEND` salary certificate (expected `employment_confirmation`) and a structured `PALGALEHT` payslip (expected `payslip`) for `Mark Test`, with application income 2500 EUR and document income 2200 EUR. Both document checks retain strict extraction, reliability, comparison, and unchanged-application assertions; a successful payslip check cannot hide a certificate failure. If either document check fails, the runner writes a timestamped sanitized `e2e-document-diagnostics-*.json` artifact containing returned values, reliability flags, comparison statuses, warnings, and evidence-validation booleans, without raw document text or credentials. Reports and API logs use unique timestamped filenames, so Standard runs cannot overwrite Live AI results. The income comparison assertion requires the answer to include both incomes, the backend-computed 300 EUR difference, and wording that the document income is lower. It explicitly rejects the known incorrect 1900 EUR application-income claim. The offer answer must identify the lowest eligible simulated bank and its actual monthly payment. Results that cannot be validated deterministically are marked `NEEDS_REVIEW`, not `PASS`. These checks use lexical and numeric response matching; they can fail on a correct but differently phrased answer and cannot prove general semantic correctness.

### Reports and troubleshooting

Each run writes ignored artifacts to `test-results\`:

- `e2e-report-*.json` — timestamped structured mode, totals, and individual check results.
- `e2e-report-*.md` — timestamped readable PASS / FAIL / SKIP / NEEDS REVIEW summary.
- `e2e-document-diagnostics-*.json` — timestamped sanitized Document Intelligence diagnostics, written only when a fixture check fails.
- `e2e-api-*.stdout.log` and `e2e-api-*.stderr.log` — timestamped logs created only when the runner starts the API.

Authentication tokens and API keys are never included in reports. When a live factual answer fails or needs review, the report includes the response to the synthetic prompt to make the discrepancy reproducible. Exit code is nonzero for `FAIL` or `NEEDS_REVIEW`; standard-mode AI skips do not fail the run.

Common issues:

- **API unavailable:** run the Development launch profile or add `-StartApi`; the runner requires the Development OpenAPI endpoint.
- **Port already in use but OpenAPI unavailable:** stop or reconfigure the separately managed process yourself; the runner will not start a competing API process.
- **Mock authentication returns 404:** mock Smart-ID endpoints are available only in Development/Test.
- **Live tests skipped:** configure the existing OpenAI key with User Secrets or an environment variable; do not place it in source control or command output.
- **Live extraction fails:** inspect the saved response/report and provider configuration. Do not weaken the expected structured name/income checks to manufacture a pass.
- **Application state disappeared:** all backend state is in memory. The runner creates a fresh application each time and expects the current API process to retain it for the duration of that run.

The runner is complementary to xUnit, not a replacement. Use `-RunDotNetTests` to include xUnit from the script or run `dotnet test .\MortgageJourney.Api.Tests\MortgageJourney.Api.Tests.csproj` directly.
