# Mortgage Journey API

A .NET 9 ASP.NET Core prototype for a mortgage application journey. Business rules, calculations, offer generation, recommendation, and scenario simulation are deterministic C# services over in-memory application state.

> All bank offers, rates and rules in this prototype are simulated and do not represent real financial offers.

## Architecture

- `MortgageJourney.Api/Controllers` exposes the HTTP API and delegates application operations through `IApplicationToolService`.
- `MortgageJourney.Api/Services` contains application, validation, progress, offer, calculation, recommendation, summary, simulation, and simulated-submission logic.
- `MortgageJourney.Api/BankAdapters` contains `IBankAdapter` and three simulated bank implementations. They share the mortgage calculation service instead of duplicating formulas.
- `MortgageJourney.Api/Models` contains the application, status, offer, recommendation, progress, and UI-action domain models.
- `MortgageJourney.Api/Dtos` contains API requests, responses, validation issues, and structured errors.
- `MortgageJourney.Api.Tests` contains the xUnit unit tests.

`ApplicationStore` is an in-memory store. Data is lost when the API process stops; this prototype does not use a database or persistent storage.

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
5. Retrieve offer comparison data and the deterministic recommendation.
6. Optionally test changes with `POST /api/applications/{id}/simulate`. Simulation applies overrides to temporary scenario data and does not mutate the stored application.
7. Submit with `POST /api/applications/{id}/submit`. Submission requires valid complete data, generated offers, and a recommendation that references an eligible current offer. This is simulated only.

Application status is returned as a string: `Draft`, `ReadyForOffers`, `OffersGenerated`, `OfferSelected`, or `Submitted`. The prototype currently does not expose an offer-selection flow.

## Calculations, offers, and recommendations

The calculation service derives loan amount as property price minus down payment, then calculates annuity payments, total repayment, and total interest. It handles zero interest separately and uses decimal arithmetic.

Three `IBankAdapter` implementations generate simulated offers from shared application data and a configurable reference rate (`MockOffers:ReferenceRate`, default `3.5`). Mock margins, maximum terms, and minimum down-payment ratios differ by simulated bank; these are prototype parameters only, not bank policies.

Recommendations are deterministic and exclude ineligible offers. Eligible offers are scored using total interest rate (40%), monthly payment (30%), and total repayment (30%). The recommendation and its reason codes are stored on the application.

## API endpoints

| Method | Endpoint | Purpose |
|---|---|---|
| `POST` | `/api/applications` | Create a draft application |
| `GET` | `/api/applications/{id}` | Get application state |
| `PUT` | `/api/applications/{id}/personal-info` | Update personal information |
| `PUT` | `/api/applications/{id}/employment` | Update employment information |
| `PUT` | `/api/applications/{id}/financial-info` | Update financial information |
| `PUT` | `/api/applications/{id}/property` | Update property information |
| `GET` | `/api/applications/{id}/missing-fields` | List required fields still missing |
| `GET` | `/api/applications/{id}/validation` | Run business validation |
| `POST` | `/api/applications/{id}/offers` | Generate simulated bank offers |
| `GET` | `/api/applications/{id}/offers` | Retrieve offers for comparison |
| `GET` | `/api/applications/{id}/recommendation` | Retrieve or calculate a deterministic recommendation |
| `GET` | `/api/applications/{id}/summary` | Retrieve relevant application, offer, and recommendation data |
| `POST` | `/api/applications/{id}/simulate` | Simulate a scenario without changing stored application data |
| `POST` | `/api/applications/{id}/submit` | Mark a valid application as submitted (simulated) |
| `POST` | `/api/dev/sample-application` | Create a populated sample; Development only |

Errors use a common JSON envelope with a machine-readable `code`, a `message`, and an `issues` array. Common codes include `APPLICATION_NOT_FOUND`, `VALIDATION_FAILED`, `APPLICATION_INCOMPLETE`, `OFFERS_UNAVAILABLE`, `INVALID_SIMULATION`, and `INVALID_SUBMISSION_STATE`.

## Agent-ready architecture and future Mortgage Copilot

`IApplicationToolService` is a reusable application-facing facade over the same deterministic services used by the HTTP controller. Progress and UI-action logic is also deterministic. `ICopilotService` is currently a placeholder, while `IKnowledgeService` serves static prototype knowledge. The backend requires no AI configuration and makes no external AI calls.

Future Mortgage Copilot integration can call the existing application/service layer through narrowly defined tools (read state, update sections, validate, generate/compare offers, recommend, and simulate). An eventual language model should explain or invoke deterministic capabilities; it should not replace calculation, validation, eligibility, or recommendation logic. Real AI, document analysis, and real lender integrations remain out of scope.

## Build and test

```powershell
dotnet build .\MortgageJourney.Api\MortgageJourney.Api.csproj
dotnet test .\MortgageJourney.Api.Tests\MortgageJourney.Api.Tests.csproj
```
