# 0048. Mail to suppliers is sent as the signed-in person, with their own mail account

Status: Accepted (2026-12-12). Changed since by [`0066`](0066-one-mailbox-sends-to-suppliers-and-is-read-for-what-they-answer.md): mail to suppliers goes out from the organization's mailbox and not from the person's own. The personal account stays, and nothing uses it at present but its own test email.

## Decision

**Each person has at most one mail account of their own (`identity.user_mail_accounts`), and what a person sends themselves goes out from it.** It holds the address mail is sent from, the name beside it, and, where the organization sends through a mail server, the user name and password of the person's mailbox. The password is encrypted with the same data-protection purpose as the organization's mail secrets, is marked `[SensitiveData]`, never leaves Identity, and an empty password in a save keeps the saved one. The person edits it in **Settings > Mail**, a personal page open to everybody signed in (`GET/PUT /api/v1/me/mail-account`, `POST .../code`, `.../confirm`, `.../test`; `[Authorize]`, `[IgnoreOrgContext]`). The table is not audited column by column (`[NotAudited]`): it holds a secret and a code.

**How the system reaches the mail server is still the organization's** (Administration > Mail configuration, else the server's configuration file, else, on a machine that is not production, a pickup folder). The person's account only says who they are there, so what they must do follows from the way the organization sends:

- **Through a mail server (SMTP):** the person gives the password of their mailbox; the system signs in as them (user name defaults to the address). SMTP files nothing in Sent Items, so the person is sent a blind copy.
- **Through Microsoft 365:** the organization's application may send as any mailbox of the tenant, so the address has to be proved to be the person's own. A six-digit code is emailed to the address (by the system's own route) and typed back. Only a hash of the code is kept, bound to the person and the address; it lasts 15 minutes, gives five tries, and one cannot be asked for within a minute of the last. A different address is not the one that was proved. The message is filed in the person's Sent Items.
- **On a developer's machine:** nothing is asked, and the mail is written to the pickup folder, with its files beside it.

**Other services send as a person through one internal endpoint**, `POST /internal/v1/mail/send` (internal port, internal API key, never routed by the gateway). It takes the sender's id (the signed-in person of the service that asks), a request id, the recipients, subject, body and at most six files (PDF or Excel, 2.5 MB together), judges them (no line break in a subject, valid addresses, plain file names), and answers `sent`, `already_sent` or a refusal with a stable code: `mail.sender_not_configured` (no account, address not proved, or no password), `mail.not_configured` (the organization sends nothing), `mail.delivery_failed`, `mail.in_progress`. A mail server's own words come back with every email address replaced, because a server's answer repeats the address it refused.

**A request id makes asking again harmless.** `identity.mail_dispatches` keeps, for each sender and request id, only that the request came and how it ended: no address, no subject, no text. An accepted request is never sent again; one that failed is tried again; one that is on its way is not started twice (409) unless it has been on its way for five minutes, when the server that was sending it is taken to be gone. The row is written before the mail goes and the outcome after, even if the caller has gone.

## Consequences

Sending as a person needs that person to have set up their mail; a person who has not is told where (Settings > Mail) and nothing is sent. The Microsoft 365 route is proven only against a fake in the tests: the first real tenant needs the application's `Mail.Send` permission and a try. A person's mailbox password is not in the activity log (`ActivitySecretsTests` looks for it).
