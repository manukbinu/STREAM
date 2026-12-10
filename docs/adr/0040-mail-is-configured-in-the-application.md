# 0040. Email is configured in the application

Status: Accepted (2026-12-10). Extends [0039](0039-a-forgotten-password-is-reset-by-an-emailed-link.md).

## Context

The mail server could only be set in the server's configuration. The product owner asked for a screen with every field needed to send automated email, and a box to write the message.

## Decision

- **Administration, Settings, Mail Configuration**, with its own view and edit permissions. Identity owns it, because Identity sends the email.
- **Two methods:** SMTP, and Microsoft 365 through Microsoft Graph with an app registration (`Mail.Send`), for company accounts where password sending is being withdrawn.
- **Turned on, it wins** over the `Email:*` configuration; turned off, that configuration applies as before.
- **Secrets are encrypted** with ASP.NET Core data protection, never returned, and must be typed again when the server, user name or application they belong to changes.
- **The reset message** is plain text with `{name}`, `{username}`, `{link}` and `{minutes}`; it must contain `{link}`.

## Consequences

Whoever may edit this screen controls where reset links are sent, so the permission belongs to administrators only. The encryption keys must be kept with the server's backups (`DataProtection:KeysPath`): without them the saved secrets have to be entered again.
