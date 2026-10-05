# Intelligent Mortgage Journey — Copilot Instructions

This repository contains a university prototype called Intelligent Mortgage Journey / Mortgage Copilot.

Backend:
- ASP.NET Core Web API
- C#
- controller-based API
- built-in ASP.NET OpenAPI
- Scalar API Reference

Frontend:
- Nuxt 3

Architecture:
- modular monolith
- no database
- use in-memory ApplicationStore
- no microservices
- no CQRS
- no MediatR
- no unnecessary enterprise abstractions

Main principle:
- AI understands language, asks questions, chooses tools and explains results.
- C# backend performs all validation, calculations, offer generation, recommendation logic and simulations.
- Never use an LLM for deterministic financial calculations.

Preserve existing working code and endpoints.
Do not rewrite code unnecessarily.

Current flow is approximately:

personal-info
→ employment
→ financial-info
→ property
→ offers
→ recommendation
→ review
→ submit

Business logic should live in services, not directly in controllers.

Prefer structure:

Controllers/
Services/
Models/
Dtos/
BankAdapters/
Tools/

Keep code simple, readable and suitable for a university project.

All bank offers and rates are simulated.

Before finishing any coding task:
- run dotnet build
- run relevant tests
- fix failures caused by changes
- summarize files created and modified