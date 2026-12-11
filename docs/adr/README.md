# Architecture decision records

One short file per decision that would be expensive to reverse. Status is *Accepted* once the client or the plan has agreed it. "Built in" says
which stage implements it; a decision can be accepted before it is built.

| # | Decision | Built in |
|---|---|---|
| [0001](0001-service-boundaries.md) | Four processes: gateway, Identity, Administration, Audit | Stage 1 (skeleton) |
| [0002](0002-clean-architecture-and-handlers.md) | Clean Architecture; handlers without a mediator library | Stage 1 |
| [0003](0003-database-topology.md) | Two databases, schema per service, least-privilege roles | Stage 2 |
| [0004](0004-audit-columns-and-soft-delete.md) | Eight audit columns on every table; soft delete | Stage 2 |
| [0005](0005-transactional-outbox.md) | Transactional outbox instead of a message broker | Stage 2 |
| [0006](0006-authorization-model.md) | Cascading permissions, one evaluator, change feed | Stages 3 and 6 |
| [0007](0007-internal-endpoints.md) | Internal endpoints on loopback ports with API keys | Stage 1 |
| [0008](0008-package-and-version-management.md) | Central package management and version pinning | Stage 1 |
| [0009](0009-frontend-design-system.md) | Own design system; shared components only | Stage 1 (rules), Stage 2 on |
| [0010](0010-api-conventions.md) | URL versioning, one error contract, OpenAPI per version | Stage 1 |
| [0011](0011-ids-from-a-per-schema-hilo-sequence.md) | Ids from a per-schema HiLo sequence (refines 0004) | Stage 2 |
| [0012](0012-activity-events-are-raw-json-judged-one-by-one.md) | Activity events travel as raw JSON; the receiver judges each (refines 0005) | Stage 2 |
| [0013](0013-design-tokens-and-the-theme-engine.md) | Design tokens, the theme engine and the brand colour guarantee (builds on 0009) | Stage 2 |
| [0014](0014-neumorphic-glass-visual-identity.md) | One visual identity: glass layers, neumorphic controls (builds on 0009, 0013) | Stage 2 addendum |
| [0015](0015-modal-first-record-forms.md) | Records are created, edited and viewed in the shared modal; no form pages | Stage 2 addendum (core), Stages 4 and 5 |
| [0016](0016-working-context.md) | The working context: company, branch and financial period on every request and transactional table (refines 0003, 0004) | Stages 3B, 5 and 5B |
| [0017](0017-financial-years-and-periods.md) | Financial years and periods: one calendar per company, one life cycle | Stage 5B |
| [0018](0018-access-tokens-and-signing-keys.md) | Access tokens: ES256, `at+jwt`, two claims, ten minutes; one signer, published keys (refines 0006) | Stage 3 |
| [0019](0019-sessions-refresh-tokens-and-sign-in.md) | Sessions, rotating refresh tokens with theft detection, the cookie, lockout, the password gate | Stage 3 |
| [0020](0020-the-permission-catalog-and-the-evaluator-as-built.md) | The permission catalog as manifests and the evaluator as built (refines 0006) | Stage 3 (screens in Stage 6) |
| [0021](0021-propagating-permission-changes.md) | Snapshot, change feed with a cursor that cannot skip, fail-closed, deny by default (refines 0006) | Stage 3 |
| [0022](0022-the-working-context-foundation-as-built.md) | The working-context foundation as built: branch access, the period table, the share lock, named activities (refines 0016) | Stage 3B |
| [0023](0023-the-angular-session.md) | The Angular session: token in memory, refresh on use and one at a time, every tab in step (builds on 0018, 0019) | Stage 4 |
| [0024](0024-the-menu-preferences-and-appearance.md) | The server-built menu, a person's own preferences, the appearance sync and the text size (refines 0006, 0013) | Stage 4 |
| [0025](0025-keeping-the-first-load-small.md) | Keeping the first load small: icon data, a tokens entry point, lazy pages (refines 0009) | Stage 4 |
| [0026](0026-where-a-person-may-work.md) | Where a person may work: the scope in the snapshot, the context check on every request, the working-context API (refines 0016) | Stage 5 |
| [0027](0027-identitys-copy-of-companies-and-branches.md) | Identity's copy of companies and branches: events through the outbox, newest change wins, creators are given access | Stage 5 |
| [0028](0028-records-open-in-the-modal-from-the-address.md) | Records open in the modal from the address: one definition per record, the list in the address (refines 0015) | Stage 5 |
| [0029](0029-people-roles-and-access-as-built.md) | People, roles and access as built: safeguards, one version for a person, what an administrator may give | Stage 5 |
| [0030](0030-companies-branches-and-the-working-context-as-built.md) | Companies, branches and the working context as built: who sees what, a branch without a foreign key, one remembered choice per person and company | Stage 5 |
| [0031](0031-financial-years-and-periods-as-built.md) | Financial years and periods as built: what a wrong move answers, what is locked while it runs, what can be chosen in the header (refines 0017) | Stage 5B |
| [0032](0032-permission-management-as-built.md) | Permission management as built: what an administrator may give, what keeps somebody able to administer, an effective view that is the enforced one | Stage 6 |
| [0033](0033-activity-log-queries-and-delivery-as-built.md) | The activity log as built: who may read what, paging that cannot skip an entry, a delivery status that says when a source is behind | Stage 7 |
| [0034](0034-personalization-as-built.md) | Personalization as built: the server owns the settings, a colour that cannot be read is never painted, an uploaded picture is judged by its bytes | Stage 8 |
| [0035](0035-the-gateway-serves-the-application.md) | The gateway serves the application: one origin, a policy that allows scripts only from itself, files that are never stale | Stage 9 |
| [0036](0036-a-company-starts-with-its-current-financial-year.md) | A company starts with its current financial year and period: made in the same save as the company, Open, with the current month Open; the seed gives it to companies that have none | Stage 9 follow-up |
| [0037](0037-a-new-installation-starts-with-the-saved-look.md) | A new installation starts with the organization's saved look: a seed file written from a running system, applied only where the organization has no look | Follow-up |
| [0038](0038-the-sign-in-page-has-a-product-side-and-an-organization-side.md) | The sign-in page: a fixed product side beside the side the organization makes its own; pictures up to 5 MB; light by default | Follow-up |
| [0039](0039-a-forgotten-password-is-reset-by-an-emailed-link.md) | A forgotten password is reset by a link sent to the person's email: single use, short-lived, sent over any SMTP server | Follow-up |
| [0040](0040-mail-is-configured-in-the-application.md) | Email is configured in the application: SMTP or Microsoft 365, secrets encrypted, an editable reset message | Follow-up |
| [0041](0041-operations-lives-in-the-administration-service.md) | Operations lives in the Administration service for now; each of its lists may be shared by all branches or kept branch-wise | Follow-up |
| [0042](0042-suppliers-and-their-bank-accounts.md) | Suppliers have their own tables and several bank accounts, one the default; every bank change is in the log; parts of the window are shared with customers | Follow-up |

New decisions get the next number. Do not edit an accepted record to change its decision; write a new one that supersedes it.
