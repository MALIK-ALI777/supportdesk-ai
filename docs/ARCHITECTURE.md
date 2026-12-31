# SupportDesk AI — Architecture

## Components

| Part | Folder | Role |
| --- | --- | --- |
| React client | `client/` | Sign-up, dashboard, tickets, team page, assistant widget |
| ASP.NET Core API | `src/SupportDesk.Api/` | Authentication, roles, tenant isolation, tickets, SignalR hub |
| SQL Server | | Tenants, users, tickets, messages, refresh token hashes |
| Flask assistant | `ai-service/` | Retrieval over help documents, optional LangChain answer |
| MongoDB (optional) | | Assistant question and answer history |

## Data model

```
Tenant 1──* User 1──* RefreshToken
Tenant 1──* Ticket 1──* TicketMessage
User   1──* Ticket   (as customer, and as assigned agent)
```

`User`, `Ticket` and `TicketMessage` carry a `TenantId`.

## Request flow

1. The client signs in and receives an access token holding the user id, role
   and `tenant_id`.
2. On every request the API checks the token, then checks that the account is
   still active with the same role and tenant.
3. `AppDbContext` applies the tenant filter to each query; controllers then
   apply the role rules.
4. After a change is saved, `TicketRealtimeNotifier` sends it to the groups
   allowed to see it: the workspace's staff, the owning customer, and viewers
   of that ticket. Internal notes go to the staff-only group.
5. Assistant questions go through the API to the Flask service, so the browser
   never talks to it directly.

## Choices worth knowing

- **One database, shared tables.** Simple to run; isolation is enforced by
  query filters and a write guard, and checked by tests.
- **One email, one workspace.** Sign-in needs only email and password.
- **Extractive fallback.** Without a model key the assistant shows the help
  text itself instead of generating anything.
- **UTC everywhere.** Times are stored and sent as UTC; the browser shows
  local time.
