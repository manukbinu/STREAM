# 0029. People, roles and access as built: safeguards, one version for a person, and what an administrator may give

Status: Accepted (2026-12-09). Built in Stage 5 (Identity service). Builds on [0020](0020-the-permission-catalog-and-the-evaluator-as-built.md), [0021](0021-propagating-permission-changes.md) and [0026](0026-where-a-person-may-work.md).

## Context

Stage 5 gives Identity its first management screens: people (`/api/v1/administration/users`), roles (`/roles`) and a person's roles and access (`/users/{id}/access`). Each of them can lock somebody out, give somebody too much, or change what another administrator may see,
so the rules that prevent that are decisions of their own, and the plan only said "safeguards" ([`implementation-plan.md`](../implementation-plan.md) section 4.2).

## Decision

- **A person has one version.** The version of a person's profile and the version of their access page are the same number, the row's PostgreSQL `xmin`. The roles and the companies live in other tables, so every save that changes any of them also writes the person's row,
  which moves the version; a save that changes nothing writes nothing and keeps it. `PUT` compares the version it was sent first and answers 409 `conflict.stale_record` when it is not the current one, before it reads or writes anything else. The same `UPDATE ... WHERE xmin = ...`
  is the guard against two saves at once. A profile edit and an access save therefore make an older copy of each other stale, and the form saves the profile first and the access second with the version the first answer returned.
- **Safeguards are handler rules with stable codes**, each tested: `user.system_immutable` (nothing about the system identity changes), `user.cannot_change_self` (nobody switches off, deletes or resets the password of their own account: a stolen token must not be able to set a password
  without the current one), `user.last_administrator` (the last active holder of the System Administrator role cannot be switched off, deleted or lose the role), `user.outside_your_scope` (an administrator who may not use every company may not change a person who has a company or branch they
  do not have; viewing is never refused). `role.system_immutable` and `role.in_use` protect the roles the platform relies on and the roles somebody holds.
- **What an administrator may give is what they hold.** A role is `assignable` to the caller only if every permission it grants is one the caller holds (the same evaluator run on the role's grants alone, compared with the caller's snapshot); adding or removing a role they could not give is
  403 `access.role_exceeds_your_permissions`. A company is assignable when it is in the caller's own scope, and a branch only when the caller holds that branch, so somebody with some branches of a company can give those and no others (`access.outside_your_scope`). The access form shows
  what cannot be given as read-only, with the reason. These rules are a pure function (`AccessPlanner`) before they are a handler.
- **Every company or none at all.** `has_all_companies_access` belongs to the first administrator and to people made by the development command `create-user --all-companies`; no endpoint grants or removes it. Everybody else has the companies and branches they were given: a row with no branch means
  every branch of the company, including branches added later; otherwise one row per branch ([0026](0026-where-a-person-may-work.md)).
- **A password is only ever set, never read.** A new person is made with a first password and must replace it at their first sign-in; a reset gives a temporary one, ends every session of the person and ends a lockout. Neither is written to the activity log, and the hash is marked sensitive.
  Deactivating and deleting end every session as well. A username and an email address are one namespace for sign-in, so one person's username cannot be another's email address.
- **Changes reach other services at once.** The snapshot's version follows every role a person holds (not only the active ones, so switching a role off changes its holders' menus) and every change of access, status or company or branch copy: everyone's snapshot is stale after a company or branch change.
- **The personal endpoints ignore the working context.** `/me`, `/me/permissions`, `/me/navigation` and `/auth/change-password` are about the person, not a company, so a header a tab still holds for a company that has since gone cannot lock the tab out of its own menu.

## Consequences

An administrator can never be left without administrators, nor lock out the platform's own identity, nor hand out more than they hold. The cost is the cases that are refused outright (a person with access you do not have is off limits to your whole page), which is the conservative reading of an
ambiguous requirement; loosening one is a change to `AccessPlanner` and its tests. Role permissions (what a role grants) are Stage 6; until then the System Administrator role is the only one that grants anything.
