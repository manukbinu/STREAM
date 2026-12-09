# 0020. The permission catalog and the evaluator, as built

Status: Accepted (2026-12-09). Built in Stage 3; management screens in Stage 6. Refines [0006](0006-authorization-model.md).

## Decision

**The catalog is data, described in code.** `permission_nodes` is the tree (module, section, menu, page), `permission_actions` the verbs (view, create, edit, delete, restore, approve, reject, export, print, import, and the built-in `all`), and `permission_entries` says which verbs exist on which page. A flat code is
the page's code, a dot and the verb: `administration.basic.companies.company.create`. Each module is declared once, as a manifest in `Contracts` (`PermissionManifests`), written with a small builder that composes codes from keys. The migrator upserts manifests by code and deactivates what has vanished; it never deletes.
`PermissionCodes` holds the same codes as constants so `[HasPermission(...)]` is checked by the compiler; a test requires constants and manifests to agree, and an architecture test requires every code an endpoint asks for to exist. A business module has the four standard sections; a system module (Settings) lists its menus directly.

**The evaluator is one pure function** (`PermissionEvaluator`), unit-tested against every row of the specification's precedence table and the cascade cases. For a page and a verb it takes the page and all its ancestors and decides: if any node of the chain, or its permission entry, is inactive the answer is *disabled*; otherwise an explicit user denial on any
node of the chain (for that verb or for `all`) denies; otherwise an explicit user grant allows; otherwise a grant through any *active* role allows; otherwise denied. Roles only grant; denials belong to a person. The same call returns the reason for every cell (which role, at which level, or which direct rule), so the screens of Stage 6 show what is enforced.

**No super-user.** The `system-administrator` role holds `all` on every module root (kept in step with the manifests), and one initial account, `admin`, holds that role. The account is created by the migrator, only if no real user has ever existed, with a password from `Bootstrap:AdminPassword` (a secret; `setup-local.sh` generates one on first run and keeps it in the migrator's user-secrets), and must change it at first sign-in.

## Not yet

Company and branch scope in the snapshot (planned in [0016](0016-working-context.md)), the role and permission management screens and their anti-escalation safeguards (Stage 6), and the Settings pages beyond the first two (Stage 8). `/me/navigation` was built in Stage 4 ([0024](0024-the-menu-preferences-and-appearance.md)); the catalog gained `is_personal` for it.

## Consequences

A new module registers its permissions by adding a manifest and its constants; no engine code changes. A new action is a row. Because denial cascades, a denial on a module also covers pages added to it later.
