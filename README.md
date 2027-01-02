# SupportDesk AI — Multi-Tenant Support Ticket System

[![Build](https://github.com/MALIK-ALI777/supportdesk-ai/actions/workflows/build.yml/badge.svg)](https://github.com/MALIK-ALI777/supportdesk-ai/actions/workflows/build.yml)

A support desk that many companies can share without ever seeing each
other's data. Customers raise tickets, agents reply in real time, and a
help assistant answers questions from the help documents and shows its
sources.

**Stack:** ASP.NET Core 8 · Entity Framework Core · SQL Server · SignalR ·
React · Python/Flask · LangChain · MongoDB (optional) · GitHub Actions

**Demo (2 minutes):**

https://github.com/user-attachments/assets/4b25430e-df24-45be-9d87-637efd94f216

![Ticket conversation with live replies and a staff-only note](docs/screenshots/ticket-conversation.png)

| Dashboard | Help assistant |
| --- | --- |
| ![Dashboard with ticket counts](docs/screenshots/dashboard.png) | ![Assistant answer with cited help sections](docs/screenshots/assistant.png) |
| **Ticket queue** | **Team and invite code** |
| ![Ticket list with search and filters](docs/screenshots/tickets.png) | ![Team page where an admin changes roles](docs/screenshots/team.png) |

*Screenshots are taken by the end-to-end test, using demo data.*

## Features

- **Workspaces.** Creating a workspace makes you its admin. Others join with
  an invite code as customers, and an admin can promote them.
- **Three roles.** Customers see only their own tickets. Agents see the whole
  workspace, assign tickets and write internal notes. Admins can also delete
  tickets, change roles and replace the invite code.
- **Tickets.** Status, priority and category, assignment, conversation,
  search and filters. A reply moves the status to show whose turn it is.
- **Live updates.** New tickets, replies, status changes and typing indicators
  arrive over SignalR without a reload.
- **Help assistant.** Retrieval over the help documents in
  `ai-service/knowledge_base/`, with a citation for every answer.

## How tenants are kept apart

- The workspace id is inside the signed access token. It is never read from a
  URL or request body.
- Entity Framework global query filters limit every query for users, tickets,
  messages and refresh tokens to that workspace.
- Saving a row that belongs to another workspace throws.
- SignalR groups are per workspace, and joining a ticket checks the tenant.
- Another workspace's ids answer `404`, the same as ids that do not exist.
- Integration tests try each ticket endpoint and the live connection from a
  second company's admin.

## Security

- BCrypt password hashing
- 15-minute access tokens; refresh tokens rotate, and reusing an old one ends
  every session. Only token hashes are stored.
- Role changes take effect at once, including on open live connections
- Rate limiting on sign-in and registration
- The API refuses to start with the placeholder signing key
- Errors return a short message, never a stack trace

## Run locally

You need the .NET 8 SDK, SQL Server (Express is fine), Node.js 20+ and
Python 3.10+. Use three terminals, all started in the repository folder.

**1. API** (terminal 1)

```powershell
dotnet user-secrets set "Jwt:Key" "<any long random text, 32+ characters>" --project src/SupportDesk.Api
dotnet run --project src/SupportDesk.Api
```

The database and tables are created on the first start. The API listens on
`http://localhost:5000`, with Swagger at `/swagger`. For SQL Server Express,
first set the connection string:

```powershell
dotnet user-secrets set "ConnectionStrings:DefaultConnection" "Server=.\SQLEXPRESS;Database=SupportDeskAi;Trusted_Connection=True;TrustServerCertificate=True" --project src/SupportDesk.Api
```

**2. Help assistant** (terminal 2)

```powershell
cd ai-service
python -m venv .venv
.venv\Scripts\activate          # macOS/Linux: source .venv/bin/activate
pip install -r requirements.txt
python app.py
```

**3. React client** (terminal 3)

```powershell
cd client
npm install
npm run dev
```

Open `http://localhost:5173` and choose **Create a workspace**.

### Optional settings for the assistant

Set these as environment variables before `python app.py`
(see `ai-service/.env.example`):

| Variable | Effect |
| --- | --- |
| `OPENAI_API_KEY` | Answers are written by the model from the retrieved sections. Without it, the closest section is shown word for word. |
| `MONGODB_URI` | Questions and answers are stored, tagged with the workspace. |
| `ASSISTANT_SHARED_SECRET` | Only callers that send this secret are served. Set the same value as `Assistant:SharedSecret` on the API. |

## Tests

```powershell
dotnet test                                   # API: auth, roles, tenant isolation, live updates
cd ai-service; pip install -r requirements-dev.txt; pytest
cd client; npm test
```

`dotnet test` uses a temporary SQLite database, so it needs no setup. GitHub
Actions also runs the same tests on SQL Server, and then starts every service
and drives the app in a real browser (`e2e/run.py`).

## Current limits

- The help documents describe SupportDesk itself and are shared by all
  workspaces; companies cannot upload their own yet.
- Retrieval matches words (TF-IDF), so it does not understand synonyms.
- No email: no password reset or ticket notifications.
- Live updates assume a single API server.

## More

[Architecture and request flow](docs/ARCHITECTURE.md)

## Author

Malik Ali Hassan — Full-Stack Developer (ASP.NET Core, Python, React, LangChain/RAG)
