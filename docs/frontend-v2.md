# Frontend v2 — proactive mortgage education prototype

This branch is an **experimental** update to the existing SEB mortgage journey. It extends the conversation and offer presentation; it does **not** replace the deterministic eligibility and simulation calculations. SEB/Luminor/Swedbank labels refer to demonstration bank adapters only, not genuine bank offers.

## User experience additions

- The intake explains the relationship between property price, down payment and loan amount, including the need to reserve money for purchase costs and unexpected expenses.
- Saving money is not automatically treated as committing all savings as the mortgage down payment.
- At the offer stage, the customer can select a conversational priority: **lower monthly payments** or **lower total interest paid**. The priority is kept in the browser for the current demo journey and sent as a preference to the conversation model. It is **not** an underwriting field and does not modify an application or recommendation score.
- On each current offer card, **Explain Euribor** and **Explain margin** open a contextual chat answer. The frontend verifies the offer's ID against the current server scenario before attempting to explain it. The Guidance Agent is asked to retrieve the **server-owned saved offer by ID** via its approved read-only tool, and to distinguish the simulated reference rate from a live Euribor fixing. If the provider fails, the UI can provide a limited deterministic explanation using only the re-verified server offer.
- The expanded card shows a breakdown of **principal versus modeled total interest** and the actual simulated reference-rate + margin components.
- **Compare 20 vs 30 years** runs the existing read-only backend what-if simulation, without updating the stored term.
- **Amortization timeline** visualizes year-end remaining principal and cumulative interest from a new server endpoint: `GET /api/scenarios/{id}/offers/{offerId}/amortization`. The endpoint only uses the stored offer's rate, monthly payment and term; it rejects stale/nonexistent offer IDs.

## Conversation redesign: more than extraction

The v2 interaction is now **goal-aware coaching**, not just filling the next required field.

1. The server planner receives confirmed financial values, the user's conversational history, the most recent message, the current expected field (if any) and the decision priority.
2. It returns a structured plan containing `intent`, validated financial `updates`, a natural-language `reply`, an optional `followUp`, an optional `followUpField`, and up to three `suggestedReplies`.
3. The frontend displays the planner's actual explanation and chosen follow-up rather than discarding the answer and automatically switching to the next form question.
4. If the next step is advisory rather than a specific field, the frontend does not force the old field into the conversation context. If it is a field, the frontend only accepts fields that remain unfilled.
5. The visible follow-up is recorded in the server's bounded memory, allowing short next answers to refer back to the preceding question. AI-generated suggested replies appear as tappable quick responses.
6. Mortgage guidance questions are accompanied by already confirmed user inputs so the Guidance Agent should not repeatedly ask for known details. Its prompt aims for patient, concise, educational answers with one useful next step.
7. A contextual yes/no answer is routed to the planner, rather than being interpreted as permission to advance a fixed questionnaire. Existing explicit confirmation controls still govern changes to previously recorded values.
8. There is still a deterministic fallback for backend/model failures. This fallback has **intentionally limited** conversational capabilities.
9. The planner responds to each answer with its practical meaning, then asks one focused follow-up and explains why it matters. It favors short, plain-language replies, offers a small set of choices when the customer is unsure, and gives brief progress summaries at natural milestones. Numeric comparisons must come from backend simulations; the model must not estimate them.

This redesign makes the **model responsible for selecting relevant conversational next steps** but the **backend responsible for validity and calculations**. It is not a replacement for measured real-provider dialogue quality.

## Language and dialogue changes

- Expanded conversation instructions ask the LLM to recognize colloquial English, extract multiple independent fields from one utterance, respect previous conversation context and ask one useful follow-up.
- The deterministic shortcut for a named house price does not suppress a compound message that also contains income or down-payment information.
- Rule-based offline parsing recognizes common English expressions such as `bring home`, `take home` and `three grand`, but this is a limited fallback, **not proof of open-ended English understanding**.
- Both EN and ET are supported in the new UI copy. The LLM is still externally configured on the ASP.NET backend; do not place its secret in Vite environment variables.

## Security and financial grounding

1. No mortgage calculations are delegated to the LLM; all offer/eligibility/what-if figures remain server-computed.
2. A clicked offer is reloaded from the backend before a numerically specific explanation. Missing or stale offers prompt recalculation instead of displaying cached bank figures as current.
3. Rate breakdowns describe a **configured model reference rate**, not real-time Euribor. Full-period interest and amortization projections assume unchanged rates and exclude transaction costs and fees.
4. The Explain capability is read-only. No user data, bank choice or loan amount is changed without the existing explicit UI action.
5. OpenAI guidance can be unavailable without blocking the deterministic application journey.

## Suggested evaluation scenarios

| Input or action | Expected behavior |
|---|---|
| `Home price is 300k and my monthly net income is 5000` | Both facts are extracted; previously entered changes need confirmation |
| `I bring home three grand a month` | Recognized as a conversational net income; ambiguous currency or period should be clarified |
| `I have €40k saved` | Asks how much will be used as a down payment; does not assume all savings |
| `Would 20 years or 30 years be better?` | Explains trade-offs and offers a scenario-bound comparison |
| `I'm worried I can't afford the repayments` | Empathetic, precise coaching with an affordability check based on scenario tools |
| Click Explain Euribor | Names current **simulated** rate and clearly states it's not live Euribor |
| Click Explain margin | Identifies stored bank-margin component for the selected current offer |
| Click Explain after server restart | Refuses stale numeric claims; suggests generating new offers |
| Choose lower monthly payment | Saves conversational preference and discusses lower payment versus total interest |
| Click 20 vs 30 years | Read-only what-if; does not change stored application term |
| Open offer explanation | Shows principal-interest split and amortization timeline generated by backend |
| Try a new journey | Clears preference and session context with other `kl.*` keys |

## Tests / validation

- GitHub Actions workflow: TypeScript check, Vite build, .NET tests, browser smoke and accessibility checks.
- Added a unit regression covering an English utterance with two simultaneous financial facts.
- Added amortization schedule unit checks, and a browser smoke assertion for Explain controls and the year-end amortization graph.

### Manual real-model language evaluation

Start the ASP.NET backend with a valid OpenAI key configured via .NET user-secrets or `OPENAI_API_KEY`, then run:

```sh
node scripts/evaluate-conversation.mjs http://localhost:5044
```

This uses synthetic cases from `scripts/conversation-eval-cases.json`; it does not use a real borrower or upload identity data. A configured provider may incur API charges. Cases report structured intent, extracted fields and confirmation behavior; human review is still necessary for empathy, correctness of explanations and the usefulness of follow-up questions. The runner is **not** part of CI because CI has no paid provider credentials.

### Known limitations and follow-up work

- Real-provider English/Estonian phrase accuracy **must still be evaluated against a representative labeled corpus**. Mocked model tests cannot establish accuracy, response quality or user learning outcomes.
- The main Conversation Controller and Copilot Orchestrator still have separate API entry points; converging these is an optional architectural refactor rather than a requirement for this demo.
- The Conversation Controller holds a bounded temporary in-memory dialogue; user preferences are stored locally for the current demo journey, not in an audited durable CRM.
- Explain actions currently support offer rates and cost, not every field of the authenticated application. A shared structured Explain API could be added later.
- No production banking integrations, live Euribor data, or client-advice suitability assessment are implied.
- Assess customer education with a before/after comprehension study. Suggested topics: interest vs principal, fixed versus variable risk, lifetime cost, and affordability trade-offs.
