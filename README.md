# SupportDesk AI

> **Status: core ticketing system and real-time updates complete (login, tickets API, React frontend, SignalR live updates). The RAG assistant is in progress.**

## Overview

SupportDesk AI is a multi-tenant customer support platform: companies (tenants) run their support desks in one system, customers raise tickets, agents reply in real time, and an AI assistant answers from the company's own help documents using retrieval-augmented generation (RAG) with citations.

## What exists now (Phases 1 + 2a + 2b + 3)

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
- Ticket backend (Phase 2a): `Ticket` and `TicketMessage` models with status
  (`Open`, `InProgress`, `WaitingOnCustomer`, `Resolved`, `Closed`) and
  priority (`Low`, `Medium`, `High`, `Urgent`) enums, stored as strings
- Ticket endpoints (all require a JWT; enums travel as names in JSON):
  - `GET /api/tickets` — list with `status`, `priority`, `search`,
    `assignedToMe` and `unassignedOnly` filters
  - `GET /api/tickets/stats` — role-scoped counts for the dashboard
  - `GET /api/tickets/{id}` — ticket detail with its messages
  - `POST /api/tickets` — create (staff can create on behalf of a customer)
  - `PUT /api/tickets/{id}` — partial update of title/description/priority/category
  - `PATCH /api/tickets/{id}/status` — status change
  - `PATCH /api/tickets/{id}/assign` — assign/unassign (Agent/Admin only)
  - `DELETE /api/tickets/{id}` — delete (Admin only)
  - `GET /api/tickets/{id}/messages` and `POST /api/tickets/{id}/messages`
- Role rules enforced in the controller: customers only ever see and edit
  their own tickets (other customers' ticket ids return 404), agents see all
  tickets, only admins can delete. Internal notes are staff-only and never
  shown to customers. Replies move the status between `InProgress` and
  `WaitingOnCustomer` so it reflects whose turn it is.

- React frontend (Phase 2b, `client/`, Vite + JavaScript, no TypeScript):
  - Login/register pages (public registration offers Customer or Agent;
    the API refuses Admin sign-ups), protected routes, session restore on
    reload via `GET /api/auth/me`
  - API client with JWT bearer auth and one automatic refresh-token
    rotation + retry on a 401 (concurrent 401s share a single refresh)
  - Dashboard with role-scoped ticket counts from `GET /api/tickets/stats`
    (staff also see unassigned / assigned-to-me) and recently updated tickets
  - Ticket list with search and status/priority filters (staff also get
    assigned-to-me / unassigned queue filters)
  - Ticket detail with conversation, reply box, status change
    (customers only close/reopen, matching the API rules), assign-to-me /
    unassign for staff, staff-only internal notes, edit form, and
    admin-only delete
  - New-ticket form with category and priority
  - The API allows the Vite dev origin (`http://localhost:5173`) via CORS

- Real-time updates (Phase 3, SignalR):
  - `TicketHub` at `/hubs/tickets`, JWT-authenticated (the React client
    passes the token via SignalR's `accessTokenFactory`; the API only
    accepts the query-string token form on hub paths)
  - Role-scoped groups: staff receive every ticket event, a customer
    only events for their own tickets, and internal notes are pushed
    only to staff viewing that ticket
  - Ticket create/update/status/assign/delete and new messages are
    broadcast after they are saved, so dashboards, ticket lists and
    the open ticket refresh live without a reload
  - Typing indicators on the ticket page, including a staff-only
    variant for internal notes; automatic reconnect with group rejoin,
    and an honest "live updates off" label if the hub is unreachable

Not built yet: tenants, Python/Flask RAG service, MongoDB chat history, automated tests.

## Planned Features

- Multi-tenant workspaces with tenant isolation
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
   - `dotnet ef migrations add InitialCreate --project src/SupportDesk.Api` (use a new migration name, e.g. `AddTickets`, when adding the ticket tables to an existing database)
   - `dotnet ef database update --project src/SupportDesk.Api`
4. Run the API:
   - `dotnet run --project src/SupportDesk.Api`
5. Open the Swagger UI URL printed in the console (Development environment) to try the auth endpoints.
6. Run the React frontend (Node.js 18+):
   - `cd client`
   - `cp .env.example .env` (adjust `VITE_API_BASE_URL` if the API is not on `http://localhost:5000`)
   - `npm install`
   - `npm run dev` — then open `http://localhost:5173`

## Roadmap (Phases)

- [x] Phase 1 — Foundation: solution structure, database schema, authentication (JWT + refresh-token rotation), roles
- [x] Phase 2 — Tickets: ticket CRUD, assignment, status workflow *(backend in Phase 2a, React frontend in Phase 2b; tenant isolation not built yet)*
- [x] Phase 3 — Real-time: SignalR hub for live ticket updates, messages and typing indicators
- [ ] Phase 4 — AI assistant: Python/Flask microservice, LangChain RAG over help documents, answers with citations, MongoDB chat history
- [ ] Phase 5 — Tests & polish: automated tests, validation, error handling, README/demo updates

## Architecture

See [docs/ARCHITECTURE.md](docs/ARCHITECTURE.md).

## Author

Malik Ali Hassan — Full-Stack Developer (ASP.NET Core, Python, React, LangChain/RAG)
