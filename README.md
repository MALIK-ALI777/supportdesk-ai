# SupportDesk AI

> **Status: In Progress — Phase 1 (foundation/auth) code landed locally, pending CI verification on push.** Built in phases, with commits landing as each phase is completed. No finished/deployed claims yet.

## Overview

SupportDesk AI is a multi-tenant customer support platform: companies (tenants) run their support desks in one system, customers raise tickets, agents reply in real time, and an AI assistant answers from the company's own help documents using retrieval-augmented generation (RAG) with citations.

## What exists now (Phase 1)

- ASP.NET Core Web API project (`src/SupportDesk.Api`, .NET 8)
- EF Core + SQL Server data layer (`AppDbContext`)
- `User` and `RefreshToken` models; roles as an enum (`Admin`, `Agent`, `Customer`) carried in JWT role claims
- Authentication endpoints:
  - `POST /api/auth/register` (public registration cannot create Admin accounts)
  - `POST /api/auth/login`
  - `POST /api/auth/refresh` (refresh-token rotation with reuse detection; only token hashes are stored)
  - `POST /api/auth/logout` (revokes the refresh token)
  - `GET /api/auth/me` (requires a valid access token)
- BCrypt password hashing
- Swagger UI with Bearer (JWT) support in Development
- GitHub Actions workflow that restores and builds the API with .NET 8 on push/pull request

Not built yet: tenants, tickets, SignalR real-time chat, React frontend, Python/Flask RAG service, MongoDB chat history, automated tests.

## Planned Features

- Multi-tenant workspaces with tenant isolation
- Ticket management (create, assign, prioritise, resolve)
- Real-time ticket updates and chat with SignalR
- LangChain RAG assistant that answers from help-centre documents and cites its sources
- Chat history stored in MongoDB

## Tech Stack

C# · ASP.NET Core Web API · Entity Framework Core · SQL Server · JWT · SignalR · React · JavaScript · Python · Flask · LangChain · RAG · MongoDB · Git/GitHub

## Run locally

Prerequisites: .NET 8 SDK and a local SQL Server instance.

1. Set the connection string in `src/SupportDesk.Api/appsettings.json` (`ConnectionStrings:DefaultConnection`), or override it with the environment variable `ConnectionStrings__DefaultConnection`.
2. Set a real JWT signing key (at least 32 characters) via user-secrets or environment variable — never commit a real secret:
   - `dotnet user-secrets set "Jwt:Key" "<your-long-random-secret>" --project src/SupportDesk.Api`
   - or set environment variable `Jwt__Key`.
3. Create the database schema with EF Core migrations:
   - `dotnet tool install --global dotnet-ef` (once)
   - `dotnet ef migrations add InitialCreate --project src/SupportDesk.Api`
   - `dotnet ef database update --project src/SupportDesk.Api`
4. Run the API:
   - `dotnet run --project src/SupportDesk.Api`
5. Open the Swagger UI URL printed in the console (Development environment) to try the auth endpoints.

## Roadmap (Phases)

- [ ] Phase 1 — Foundation: solution structure, database schema, authentication (JWT + refresh-token rotation), roles *(in progress: auth code done, CI verification pending)*
- [ ] Phase 2 — Tickets: ticket CRUD, assignment, status workflow, tenant isolation
- [ ] Phase 3 — Real-time: SignalR hubs for live ticket updates and chat
- [ ] Phase 4 — AI assistant: Python/Flask microservice, LangChain RAG over help documents, answers with citations, MongoDB chat history
- [ ] Phase 5 — Tests & polish: automated tests, validation, error handling, README/demo updates

## Architecture

See [docs/ARCHITECTURE.md](docs/ARCHITECTURE.md).

## Author

Malik Ali Hassan — Full-Stack Developer (ASP.NET Core, Python, React, LangChain/RAG)
