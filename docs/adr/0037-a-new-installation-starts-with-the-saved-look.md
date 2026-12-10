# 0037. A new installation starts with the organization's saved look

Status: Accepted (2026-12-10). Builds on [0034](0034-personalization-as-built.md).

## Context

The look an administrator set (the organization's defaults and an organization theme called "default") lived only in the database of the server it was made on. A new server started with the application's own colours, and had to be set up by hand again. New people on the same server already start with the organization's defaults, which is what the three layers of 0034 are for.

## Decision

- **The look is a file in the repository**, `Administration.Infrastructure/Persistence/Seed/organization-look.json`: the organization's default for each setting (and whether it is locked) and its themes. It is built into the migrator. It holds no secret: colours, fonts and layout choices.
- **It is written from a running system**, not by hand: `scripts/db/export-look.sh` reads the organization's defaults and organization themes from the database and writes the file. People's own choices and themes are not part of it, nor is the sign-in page (its words and pictures).
- **The seed applies it to a server that has no look**: the defaults are added only where the organization has said nothing about any setting (a removed one included), and each theme only where the organization has never had one of that name. So it never takes an administrator's choice away, and it is safe to run again. The test databases are not seeded with it.
- **The file is judged like a save from the screens** (`OrganizationLook`: the settings registry, the theme rules and the lock rules). A file that says anything the application would refuse is refused whole, and the migrator says what.

## Consequences

A new server looks like the one the file was written from, and everybody on it, new people included, starts with that look. Changing it later on one server does not change the file: export it again and commit it, or the next new server gets the old look. An existing server is never changed by a new file; its administrator changes it on the screens.
