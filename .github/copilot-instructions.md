
# SEB Intelligent Mortgage Journey

## Project Goal
Build an AI-assisted mortgage comparison and application
prototype for the TalTech SEB project.

## Technology
- Backend: ASP.NET Core / C#
- Frontend: Nuxt 3
- Preserve existing code, project structure, conventions
  and working functionality whenever possible.

## User Journey
Phase A: Guest Mortgage Comparison
- No login required.
- Collect mortgage-related financial information.
- Calculate indicative mortgage affordability.
- Compare simulated mortgage offers from multiple banks.
- Support scenario changes and explanations.

Phase B: Authenticated Mortgage Application
- User voluntarily continues with an application.
- Authentication through Smart-ID (mock if necessary).
- Transfer the selected scenario into an application.
- Collect additional personal information and documents.
- Explicitly confirm before submitting to banks.

## AI Architecture
Use three logical AI roles:

1. Mortgage Copilot Orchestrator
   - Coordinate AI interactions.
   - Route tasks to specialist agents.
   - Do not perform financial calculations itself.

2. Mortgage Guidance Agent
   - Help users understand mortgage requirements.
   - Explain calculated offers and comparisons.
   - Assist with financial input collection.
   - Support what-if scenario analysis.

3. Document Intelligence Agent
   - Extract and interpret uploaded documents.
   - Identify missing or conflicting information.
   - Require user confirmation for extracted fields.

## Backend Responsibilities
Keep these deterministic, not LLM-based:
- Input validation
- Mortgage calculations
- Affordability rules
- Bank adapters
- Offer ranking
- Application state transitions
- Authentication and authorization

## Data Model
Keep MortgageScenario separate from MortgageApplication.

MortgageScenario:
- Used for guest comparison.
- Does not require user identity.
- Can be converted into an application after login.

MortgageApplication:
- Associated with an authenticated user.
- Contains personal data, documents and application status.

## Security and Data Integrity
- Never trust the LLM for authorization decisions.
- Never let the LLM directly modify financial values.
- Validate all proposed changes in backend services.
- Require confirmation for sensitive actions.
- Do not log sensitive user or document data.
- Label mock bank offers as indicative simulations.
- Never claim that an indicative offer is a loan approval.

## Development Rules
- Prefer incremental changes over large rewrites.
- Reuse existing services and models where appropriate.
- Do not create unnecessary microservices or AI agents.
- Follow existing naming and architectural conventions.
- Add tests for new business logic.
- Explain planned changes before implementing them.
- Keep the solution realistic for a student MVP.

## Backend structure

The backend is a feature-based modular monolith. Keep related controllers,
services, models, contracts, and storage together under
`MortgageJourney.Api/Features/{Authentication,Applications,Scenarios,MortgageOffers,Documents,Copilot}`.
Place only genuinely cross-feature HTTP contracts or utilities in `Shared`, and
keep dependency registration in `Infrastructure/DependencyInjection`.
Preserve the existing API routes, JSON contracts, authorization checks, and
deterministic mortgage calculations. Document Intelligence belongs to
`Documents`; Copilot guidance and orchestration belong to `Copilot`.