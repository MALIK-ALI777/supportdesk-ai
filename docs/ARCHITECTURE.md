# SupportDesk AI — Planned Architecture

Status: In Progress (Phase 1 auth, Phase 2a tickets backend and Phase 2b React frontend landed; SignalR and RAG planned).

## Components

1. **React frontend** — Admin/Agent/Customer dashboards, ticket views, live chat UI. *(Phase 2b: Vite + JavaScript app in `client/` — login/register, role-aware dashboard, ticket list/detail/create, internal notes for staff; live chat UI arrives with SignalR in Phase 3)*
2. **ASP.NET Core Web API** — tenants, users, roles, tickets; Entity Framework Core over SQL Server; JWT access tokens with rotating refresh tokens; role-based authorization (Admin/Agent/Customer); tenant isolation enforced on every query. *(Phase 1: users, roles, JWT + refresh-token rotation; Phase 2a: ticket CRUD, assignment, status workflow and internal notes with role rules — customers own-tickets only, agents all tickets, admins delete)*
3. **SignalR hubs** — real-time ticket updates, agent/customer chat, notifications. *(planned)*
4. **Python/Flask AI microservice** — LangChain RAG pipeline over each tenant's help-centre documents; answers include citations to source chunks; called by the API over HTTP. *(planned)*
5. **MongoDB** — chat history and AI conversation logs. *(planned)*
6. **SQL Server** — tenants, users, roles, tickets, messages metadata, refresh tokens. *(Phase 1: users + refresh tokens; Phase 2a: tickets + ticket messages)*

## Request Flow (planned)

Customer raises ticket (React) -> API validates JWT + tenant -> ticket saved (SQL Server) -> SignalR notifies agents -> agent replies live -> AI assistant can draft/answer from help docs via Flask RAG service with citations -> conversation stored in MongoDB.

## Security Notes

- Short-lived JWT access tokens (15 minutes by default), rotating refresh tokens with reuse detection; only SHA-256 hashes of refresh tokens are stored
- Passwords hashed with BCrypt
- Public registration cannot create Admin accounts
- Role checks on every endpoint; customers are scoped to their own tickets and internal notes are staff-only *(tenant scoping not built yet)*
- Input validation and consistent error responses

## Phases

Phase 1 foundation/auth, Phase 2 tickets, Phase 3 SignalR realtime, Phase 4 RAG assistant, Phase 5 tests & polish. See README roadmap.
