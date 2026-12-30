# Account and Password

## Signing in and sessions
Sign in with the email and password you registered with. Your session
uses a short-lived access token (15 minutes) plus a refresh token, so
the app can renew your session without asking for your password again.
Refresh tokens rotate on every use: if an old refresh token is presented
again, the whole session family is revoked and you must sign in again.
This reuse detection protects your account if a token is ever stolen.

## Forgotten password
There is no self-service password reset email yet. If you cannot sign
in, contact your workspace admin, who can verify your identity and help
you regain access. Never share your password with support staff; no one
from the support team will ever ask for it.

## Changing your password
Password changes are not available in the app yet. Until that ships,
choose a strong, unique password when you register and do not reuse a
password from another service. Passwords are stored hashed with BCrypt,
never in plain text.
