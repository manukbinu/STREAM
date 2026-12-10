# 0039. A forgotten password is reset by a link sent to the person's email

Status: Accepted (2026-12-10). Supersedes the "forgotten password" bullet of [0038](0038-the-sign-in-page-has-a-product-side-and-an-organization-side.md).

## Context

A forgotten password could only be reset by an administrator; reset by email was deferred until email could be sent. The product owner asked for it.

## Decision

- **Any SMTP server.** `Email:*` settings on Identity, no provider-specific code and no new package (`System.Net.Mail`, STARTTLS). In development with no server, messages are written to `.run/mail/`.
- **The answer never tells** whether a name or address has an account. Email is sent in the background, so the request does not wait for the mail server.
- **The link** works once, for 30 minutes (`Auth:PasswordResetLifetime`); only the newest one works; changing the password or email address by any route voids it. The database holds only a hash. The token follows `#` in the address, so servers and proxies do not log it. The address starts with `Auth:ApplicationUrl`, never with anything from the request.
- **Limits.** One email per person per two minutes, and ten requests a minute per client address.
- **Using it** applies the usual password rules, ends every session of the person and any lockout, and is written to the activity log, as is asking for it.
- An administrator can still reset a password; that is the way for a person with no email address.

## Consequences

Whoever controls a person's mailbox controls their account, so the mailbox needs to be protected. Queued email is held in memory: one lost to a restart is asked for again.
