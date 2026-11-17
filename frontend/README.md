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
