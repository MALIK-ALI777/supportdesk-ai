# SupportDesk AI

> **Status: In Progress** — built in phases, with commits landing as each phase is completed. No finished/deployed claims yet.

## Overview

SupportDesk AI is a multi-tenant customer support platform: companies (tenants) run their support desks in one system, customers raise tickets, agents reply in real time, and an AI assistant answers from the company's own help documents using retrieval-augmented generation (RAG) with citations.

## Planned Features

- Multi-tenant workspaces with tenant isolation
- JWT authentication with refresh-token rotation
- Role-based access: Admin, Agent, Customer
- Ticket management (create, assign, prioritise, resolve)
- Real-time ticket updates and chat with SignalR
- LangChain RAG assistant that answers from help-centre documents and cites its sources
- Chat history stored in MongoDB

## Tech Stack

C# · ASP.NET Core Web API · Entity Framework Core · SQL Server · JWT · SignalR · React · JavaScript · Python · Flask · LangChain · RAG · MongoDB · Git/GitHub

## Roadmap (Phases)

- [ ] Phase 1 — Foundation: solution structure, database schema, authentication (JWT + refresh-token rotation), roles
- [ ] Phase 2 — Tickets: ticket CRUD, assignment, status workflow, tenant isolation
- [ ] Phase 3 — Real-time: SignalR hubs for live ticket updates and chat
- [ ] Phase 4 — AI assistant: Python/Flask microservice, LangChain RAG over help documents, answers with citations, MongoDB chat history
- [ ] Phase 5 — Tests & polish: automated tests, validation, error handling, README/demo updates

## Architecture

See [docs/ARCHITECTURE.md](docs/ARCHITECTURE.md).

## Author

Malik Ali Hassan — Full-Stack Developer (ASP.NET Core, Python, React, LangChain/RAG)
