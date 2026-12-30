# Troubleshooting

## The page says live updates are off
Live updates use a SignalR connection to the API. If the page says live
updates are off, your ticket data is still safe; the page simply will
not refresh itself. Check your connection, then reload the page. The
client also reconnects on its own when the connection comes back.

## I was signed out unexpectedly
Sessions are revoked if a refresh token is reused, which can happen if
the same account is signed in from a copied browser profile. Sign in
again with your email and password. If it keeps happening, tell an
admin which browser and device you use so they can investigate.

## A ticket I expect is missing
Customers only see tickets they raised themselves. If a colleague raised
the ticket, it will not appear in your list; ask them for the ticket
link or ask an agent to raise a copy on your behalf. Also check the
status and search filters on the ticket list, which can hide tickets.

## The assistant cannot answer my question
The AI assistant answers only from these help documents and cites the
sections it used. If your question is not covered, it will say so
instead of guessing. In that case, raise a ticket and a human agent
will help you.
