# SupportDesk AI — Planned Architecture

Status: In Progress (design phase; implementation lands phase by phase).

## Components

1. **React frontend** — Admin/Agent/Customer dashboards, ticket views, live chat UI.
2. **ASP.NET Core Web API** — tenants, users, roles, tickets; Entity Framework Core over SQL Server; JWT access tokens with rotating refresh tokens; role-based authorization (Admin/Agent/Customer); tenant isolation enforced on every query.
3. **SignalR hubs** — real-time ticket updates, agent/customer chat, notifications.
4. **Python/Flask AI microservice** — LangChain RAG pipeline over each tenant's help-centre documents; answers include citations to source chunks; called by the API over HTTP.
5. **MongoDB** — chat history and AI conversation logs.
6. **SQL Server** — tenants, users, roles, tickets, messages metadata, refresh tokens.

## Request Flow (planned)

Customer raises ticket (React) -> API validates JWT + tenant -> ticket saved (SQL Server) -> SignalR notifies agents -> agent replies live -> AI assistant can draft/answer from help docs via Flask RAG service with citations -> conversation stored in MongoDB.

## Security Notes (planned)

- Short-lived JWT access tokens, rotating refresh tokens with reuse detection
- Passwords hashed (ASP.NET Core Identity / BCrypt)
- TenantId scoping on all data access; role checks on every endpoint
- Input validation and consistent error responses

## Phases

Phase 1 foundation/auth, Phase 2 tickets, Phase 3 SignalR realtime, Phase 4 RAG assistant, Phase 5 tests & polish. See README roadmap.
