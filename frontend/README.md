# Intelligent Mortgage Journey frontend

This is the Vite + React frontend for the mortgage application prototype.

## Structure

- `src/` — application UI, screens, utilities, and data
- `public/` — static assets such as favicon and robots.txt
- `.figma/` — exported Figma Make config and design assets
- `index.html` — Vite app entry point
- `vite.config.ts` — Vite configuration

## Run locally

```bash
npm install
npm run dev -- --host 0.0.0.0 --port 8443
```

Open:

http://localhost:8443/

## Production build

```bash
npm run build
```

## Notes

- This frontend is the active app for the project; stale Nuxt-generated folders were removed.
- The project uses Vite and React, with the mortgage flow implemented under `src/`.

## Demo behavior and important limitations

- All lender names, rates, affordability outcomes and Smart-ID steps are simulated. Never enter real personal codes or sensitive documents in this prototype.
- Existing journeys survive a frontend page refresh while the API remains running. Use **Start a completely new demo application** to reset; restarting the API loses its in-memory data.
- Confirming a suggested net-income correction refreshes the backend's affordability check and eligible offer selection. Income alone does not change the fixed mock bank's monthly payment.
- For backend tests, run `dotnet test MortgageJourney.Api.Tests/MortgageJourney.Api.Tests.csproj` from the repository root.

## Current architecture

The user-facing flow deliberately contains **four active routes**:
`/` (welcome), `/intake` (conversational scenario and mock offers),
`/login` (simulated Smart-ID), and `/application` (review and demo submission).
The previous unused status/decision/offer-page implementation was removed, not reintroduced behind a second navigation flow.

- `src/screens/Intake.tsx`: conversational intake controller, validation and scenario orchestration
- `src/screens/intake/OfferPanels.tsx`: indicative offers, bank comparison and what-if displays
- `src/screens/intake/recommendation.ts`: deterministic weighted frontend recommendation that matches the modeled backend criteria
- `src/screens/FinalApplication.tsx`: authenticated application controller, upload and confirmation state
- `src/screens/application/DocumentUploadCard.tsx`: shared upload/analysis presentation, used in both early-attachment and document steps
- `src/screens/application/MortgageSummary.tsx`: read-only summary of the currently selected simulated offer
- `src/lib/serverMessages.ts`: Estonian/English presentation for backend error codes, field violations and document review findings
- `src/features/mortgage-flow/`: active navigation and persisted demo session

Backend response codes and field identifiers remain **unchanged**. Frontend messages are localized at the display boundary; raw backend text is not assumed to be in the UI language. Free-form AI content is still only as reliable as the current model/provider behavior and is not a substitute for deterministic validation.

## Accessibility and regression testing

The CI workflow runs TypeScript validation, the Vite production build, the .NET test suite and the Playwright browser journey. Playwright integrates `@axe-core/playwright` to check WCAG 2.0/2.1 A and AA rules on the welcome, intake, simulated-offer, login, application and confirmation milestones, also in English and at mobile width. Color contrast, visible keyboard focus, correctly labelled controls, reduced-motion preferences, document upload accessibility and the mobile assistant dialog are treated as functional requirements.

See [accessibility checklist](../docs/accessibility.md) for the automated scope and separate manual keyboard/screen-reader steps. **An automated axe pass is not a claim of full WCAG conformance.**

To reproduce the browser run locally after the API and frontend are running:

```bash
npm ci
npm install --no-save playwright@1.58.0 @axe-core/playwright@4.10.2
npx playwright install chromium
node tests/smoke.mjs
```
