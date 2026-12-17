# Intelligent Mortgage Journey — Copilot and guided application

## Architecture and trust boundaries

The user-facing Copilot uses a **server-side contextual conversation planner**, an allow-listed collection of backend operations, and the existing deterministic financial and application services. The model is responsible for understanding a message, identifying any missing information, and proposing a tool action. It is **not** allowed to calculate bank offers, decide eligibility, impersonate the user or submit an application.

1. React \`Intake.tsx\` sends an ET/EN text turn, an opaque session ID, confirmed public mortgage scenario values, expected field, and the optional server scenario ID to \`POST /api/copilot/conversation\`.
2. \`MortgageConversationMemory\` maintains up to 16 bounded, **in-memory** dialogue turns (plus a pending What-if field) for the current session. Sessions expire after an hour and are not stored in a database. A new browser journey starts a new conversation.
3. \`MortgageConversationController\` gives the LLM the bounded conversation and structured scenario state. The strict \`respond_to_mortgage_turn\` output selects one of four actions: \`provide_data\`, \`clarify\`, \`question\` or \`what_if\`. User content and prior messages are untrusted.
4. \`provide_data\`: the server filters to approved financial fields, checks numeric ranges and flags changes to previously entered values for confirmation. The React client checks the candidate with existing scenario validation. The model does **not** write the application.
5. \`question\`: the server calls the existing \`MortgageGuidanceAgent\`, which can invoke approved **read-only, scenario-bound** tools for mortgage knowledge, actual indicative offers, and DSTI/LTV assessments. The authenticated assistant still uses the existing review, offer and document-analysis tools.
6. \`what_if\`: the server calls \`GuestScenarioSimulationEngine\` with the current stored scenario and an allow-listed override. The engine validates with existing backend rules and recalculates offers and stress-test assessments using bank adapters. It can compare multiple terms and search a target monthly payment via a bounded numeric search. No scenario changes are committed.
7. A What-if result appears as a comparison of before/after bank offers, total repayment, DSTI and LTV. Applying an alternative requires the user's separate **explicit UI action**; the application is then revalidated and offers must be recalculated.
8. The authenticated application uses a three-step guided React UI: personal and employment details, supporting documents with optional AI analysis, and review/submit. All personal information is handled by authenticated ASP.NET endpoints. Mock Smart-ID and indicative lender adapters remain prototypes.

## Endpoints

- \`POST /api/copilot/conversation\` — conversational orchestration (guest; rate limited)
- \`POST /api/scenarios/{scenarioId}/simulate\` — read-only guest What-if, including income and loan-obligation alternatives
- \`POST /api/copilot/interactions\` — existing server Guidance Agent for grounded explanations
- \`POST /api/applications/{id}/simulate\` — authenticated application-level What-if
- Existing application update/offer/selection/document/review/submit endpoints — unchanged trust boundary

The previous \`POST /api/copilot/intake\` endpoint is retained for compatibility, but the new UI uses the conversation endpoint when a model is available. If the provider fails or is not configured, React clearly announces a **limited rules-based fallback**. Fallback is less flexible than the language model, and no claims of unlimited natural-language understanding should be made.

## Setup

The OpenAI API key belongs **only** in ASP.NET backend secrets, never in React or \`VITE_\` variables:

\`\`\`sh
dotnet user-secrets set "MortgageGuidance:ApiKey" "YOUR_OPENAI_API_KEY" --project MortgageJourney.Api
\`\`\`

Restart the API. The configured model must support OpenAI Responses function calling and strict structured output. The solution is an integration prototype; connecting a provider requires a valid account and may incur usage charges.

## Security and privacy

- The pre-login chat accepts financial scenario details only. A guest email address or 11-digit Estonian personal code is rejected. Do not enter real sensitive identity data in this chat.
- All model-proposed values must pass deterministic validation and previously confirmed values cannot be silently overwritten.
- Generated offers are **simulated**, not binding bank quotes. The backend retains authoritative 50% stress-DSTI, 85% LTV, 6% minimum stress rate, and loan-term rules.
- Server conversation memory is short-lived, process-local and bounded; it is not production-grade persistent conversation state. Deploying multiple replicas needs a privacy-reviewed durable state store.
- Model output and document extraction may be inaccurate; the backend remains authoritative. No unauthorized application actions, identity operations, document uploads or submission actions are exposed as model tools.
- Test suites include controlled model responses and browser/backend checks. **Real-provider language accuracy, Estonian spelling tolerance, and hallucination rates must be measured separately** on a representative conversation evaluation set.
- Before production, perform privacy and regulatory review, secure storage, auditing, user-consent design, real Smart-ID, resilient provider limits and human approval for consequential actions.
