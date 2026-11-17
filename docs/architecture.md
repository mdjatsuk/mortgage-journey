# Backend architecture

Mortgage Journey is a feature-based modular monolith. It remains one ASP.NET
Core application and one deployable process; the feature folders provide
ownership boundaries without introducing distributed-system complexity.

## Structure

```text
MortgageJourney.Api/
├── Features/
│   ├── Authentication/     # Mock Smart-ID, JWT options and auth endpoint
│   ├── Applications/      # Authenticated application lifecycle and storage
│   ├── Scenarios/         # Guest scenarios, validation and conversion
│   ├── MortgageOffers/    # Deterministic calculations, ranking and bank adapters
│   ├── Documents/         # Upload storage and document intelligence
│   └── Copilot/           # Orchestration, guidance, capabilities and knowledge
├── Shared/
│   ├── Contracts/          # Stable HTTP request/response contracts
│   └── Services/           # Cross-feature validation service
└── Infrastructure/
    └── DependencyInjection/ # Composition-root registration extensions
```

The current namespaces remain compatible with the existing code and tests while
files are organized by feature. Namespace migration can be done independently
when the public internal API is next versioned.

## Responsibilities and dependencies

- **Authentication** owns mock Smart-ID challenges, JWT creation and the
  authentication controller. It does not own application authorization.
- **Scenarios** owns anonymous mortgage scenarios and scenario-to-application
  conversion. A scenario has no user identity.
- **Applications** owns authenticated application state, ownership checks,
  validation/progress, offers selected on an application, review and simulated
  submission.
- **MortgageOffers** owns all deterministic financial calculations, affordability
  rules, simulated bank adapters, offer generation and recommendation ranking.
  It does not depend on Copilot or OpenAI.
- **Documents** owns application document metadata, extracted text, structured
  extraction, evidence comparisons and stale-analysis checks.
- **Copilot** coordinates read-only guidance capabilities and the Mortgage
  Guidance Agent. The model cannot authorize users or directly mutate financial
  values.
- **Infrastructure** composes services and framework integrations. It contains
  no mortgage business rules.

The boundaries are intentionally pragmatic rather than fully isolated:

- `IBankAdapter` accepts both `MortgageApplication` and `MortgageScenario`, so
  MortgageOffers currently depends on application and scenario models. The
  adapters also depend on `IMortgageCalculationService` and
  `MockOfferSettings`.
- Applications depend on MortgageOffers for offer generation, calculations and
  recommendations, and on Documents for application-owned document review.
- Documents currently receives application identity through the document
  service and its in-memory store rather than through a separate application
  access abstraction.
- Copilot capabilities depend on read-only services from Applications,
  Scenarios, MortgageOffers and Documents. These are service-level couplings,
  not direct HTTP dependencies.

These couplings are retained deliberately for this MVP; this cleanup does not
introduce wrappers or duplicate domain models merely to make the folder
boundaries appear stricter.

```mermaid
graph TD
  HTTP[HTTP controllers] --> Apps[Applications]
  HTTP --> Scenarios[Scenarios]
  HTTP --> Documents[Documents]
  HTTP --> Copilot[Copilot]
  Apps --> Offers[MortgageOffers]
  Apps --> Documents
  Copilot --> Apps
  Copilot --> Scenarios
  Copilot --> Offers
  Copilot --> Documents
  Infrastructure[Infrastructure / DI] --> Apps
  Infrastructure --> Scenarios
  Infrastructure --> Offers
  Infrastructure --> Documents
  Infrastructure --> Copilot
```

## User journeys

The guest journey validates scenario input, calculates affordability and
generates indicative simulated offers. Scenario changes create new calculations
without requiring authentication.

The authenticated journey converts a scenario into an owned application,
collects the required sections, generates offers, optionally selects an offer,
uploads documents, reviews readiness and explicitly confirms simulated
submission. Submitted applications are immutable.

## Document Intelligence

Documents are owned by an application and are checked through application
ownership services before upload, analysis or retrieval. Text extraction is
performed locally where supported, then the configured OpenAI client may produce
structured facts. Evidence, reliability flags, comparison direction and stale
analysis state are retained so extracted values require user confirmation.

## Mortgage Guidance tool calling

The Copilot controller sends a request to the orchestrator. The orchestrator
routes guidance requests to the Mortgage Guidance Agent, which may call
registered read-only tools. Tool arguments are validated, application IDs are
bound to the authenticated user, and function-call limits are enforced before
results are returned to the model. The final response is advisory.

## Security and MVP limitations

Authorization and ownership are enforced by backend services, never by the
model. API keys and document contents are not logged. Bank offers are clearly
indicative simulations and are not loan approvals.

The stores are in-memory single-process stores. Restarting the API loses data;
the prototype has no database, queue or background worker. A future production
implementation can replace stores behind their existing services.

## React/Vite frontend integration

The active `frontend/` application is React 19 + Vite + TypeScript. It uses
the existing JSON contracts and routes, obtains a simulated Smart-ID token in
development, and sends it as a bearer token for application, document, and
Copilot calls. JWTs are kept in tab session storage rather than long-term
local storage. A browser refresh keeps the current demo journey, but a backend
restart still discards all in-memory applications and documents.

Guest and authenticated offers share the deterministic affordability thresholds.
When a user confirms a document-extracted income correction, previous offers
are invalidated and new simulated offers and affordability assessments are
generated. A lower income can change eligibility without changing fixed loan
pricing. The frontend shows the updated assessment and requires explicit
selection if the previous offer is no longer eligible.

The UI labels mock bank comparisons and Smart-ID confirmation as simulations.
OpenAPI at `/openapi/v1.json` and Scalar in Development are the source of truth
for request and response schemas.
