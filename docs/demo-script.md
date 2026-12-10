# Demonstration script

About 40 minutes, for the client. It follows one story: an organization is set up, people are given what they may do, a financial year is run, and everything that was done can be read back. The demonstration data makes the first
part instant, so the time goes on the parts that show the platform at work. Each step says what to do, what to expect and what to say.

## Before the meeting

```bash
brew services start postgresql@17                      # once
scripts/db/migrate.sh                                  # up to date
scripts/dev/run-all.sh                                 # the platform and the application on http://localhost:4200
ERP_DEMO_PASSWORD='a password of at least 12 characters' node scripts/dev/seed-demo.mjs
```

The seeder makes, through the platform's own API (so it is all logged like real use): two companies (**Northwind Trading LLC**, with the branches **Dubai Head Office** and **Abu Dhabi Branch**, and **Contoso Retail Ltd** with **London Store**), four roles (Accountant, Branch manager, Auditor,
Viewer) with permissions, five people who all use the password you chose (`demo.admin` for everything, `maya.accountant`, `omar.manager`, `sara.auditor`, `lena.viewer`), Northwind's **financial year 2026** with its twelve periods (January to March locked, April to November closed, December open) and a draft **2027**,
the organization's brand colour and the sign-in page's words. It is safe to run again. Open two browser windows: one signed in as `demo.admin`, one (a private window) for the other people. Use light mode first.

**Use a database the end-to-end tests have not used.** They add companies, and the first menu names the first company still in use: on a database the tests have touched that is one of theirs, not Northwind. On a clean one (`dropdb mainDB; dropdb activitylog`, then `scripts/db/setup-local.sh` and `scripts/db/migrate.sh`, which keep the first administrator's password) the seeder makes Northwind the first.

The same script runs as an automated test against that data: `ERP_DEMO_PASSWORD=... npm run e2e -- e2e/demo.e2e.ts` in `company-erp-ui` (it is skipped when the password is not set).

## 1. The front door (3 minutes)

1. Open the application signed out. *The sign-in page says whose it is: the organization's headline and message, its colour, its logo. It names no company, since there may be more than one.* Switch the browser to dark and back; resize to a phone width. *It is the same page, readable in both and at every size.*
2. Press Sign in with nothing typed. *Each field says what is missing, in words, beside the field.* Show and hide the password. Sign in as `demo.admin`.
3. *The shell:* the menu on the left is built by the server from what this person may do: **Administration** (Basic: Company, Branch, User, Role, Financial Management; Activity: Activity Log; Report and Settings, shown as "to be defined" until the client says what they hold), then **Settings**, and **Logout, always last**. *Every module and section is a button that opens and closes what is under it, like Financial Management inside Basic: press **Basic** to open it, and press **Administration** to close the whole module; the one that holds the page you are on opens by itself.*
   Collapse the browser to a tablet width: the menu becomes a drawer. *Say: every entry, route and button is decided by the server; the interface only follows.*

## 2. Where am I working (4 minutes)

1. The top bar says **Northwind Trading LLC, Dubai Head Office, Financial year 2026, December 2026, Open** (the one remembered from the last time). *Say: company, branch and financial period are chosen once, apply to everything, and are checked by the server on every request.*
2. Open the period selector and choose **June 2026**. *The chip says **Closed**, with a drawing and the word, never a colour alone: a closed period can be read and nothing can be posted in it.* Go back to December.
3. Choose **Contoso Retail Ltd**. *No financial year yet: the bar says so instead of staying blank.* Choose Northwind again.
4. Open a second browser tab: it starts from the server's memory; change the company there and reload this one. *Each tab keeps its own choice; two people, or two tabs, can work in two companies at once.*

## 3. The organization (6 minutes)

1. **Administration, Company.** The list: search, filters, sorting and the page are in the address, so a link to this exact view can be sent. Press **Add company**: the form opens as a modal over the list, with required fields, a country and a time zone. Type a name and press Save with the code empty: *the field says what is wrong
   before anything is sent.* Fill it in and save: *a message, and the new company is in the list and, a few seconds later, in the top bar's choices.* Choose it there: *it already has this year's financial year, open, with its twelve months and the current month open, so the top bar has a year and a period from the first moment (Financial Management, Financial Year).*
2. Click the new company's name: *the record opens over the list and the address says `?view=`; Back closes it.* Edit it, change the name, and try to close the form: *it asks before throwing the change away.* Deactivate it (it asks first and says what it means), delete it, and bring it back from the Deleted filter.
3. **Branch.** The list is the branches of the company in the top bar. Add one. Switch the company at the top: *the list changes to that company's branches and an open record closes by itself, so a form can never be saved into the wrong company.*
4. **User.** Open Maya Haddad: the tab **Roles and access** shows her role, the companies and branches she may work in (all of Northwind) and where she starts. Press **Reset password** from the list: *a temporary password, and she must choose her own.* Add a person with a first password.

## 4. Who may do what (8 minutes)

1. **Role, Accountant, Permissions.** *The matrix: every menu and page down the side, every action across the top.* The Accountant can view the company and the branches and run the financial periods (open, close, reopen), but **cannot lock a period or reopen a locked one**. Tick **Lock** on Financial Management: *the boxes under the row are ticked for you, quieter, "from Financial Management": a grant covers everything beneath it,
   including pages added later.* Cancel. Open **System Administrator**: *read-only, the platform relies on it.*
2. **Role, People**: who holds Accountant; add and remove a person (it asks first; the last administrator can never be removed).
3. **User, Maya, Permissions.** Give her a rule directly: **take away** *View* on **Branch**. *A reason is required, and it is kept.* Press **Effective permissions**: *for every page and action it says whether she may, and why: "From role Accountant", "Taken away directly: the reason you typed." This is the answer the server enforces, not a copy of the rules.* Remove the rule.
4. **Live change.** In the private window sign in as `lena.viewer` (a Viewer: companies and branches only) and open **Company**. In the first window open **Role, Viewer, Permissions** and add **View** on **User**. Save. *In Lena's window, press anything that talks to the server (open Branch): the menu gains **User** without her signing in again.* Take it away again.
5. *Say: nobody can give what they do not hold, change a role that grants more than they hold, lock themselves out of managing access, or leave the platform without an administrator: the server refuses, with a reason; the tests prove it.*

## 5. A financial year (8 minutes)

1. **Financial Management, Financial Year.** *2026: twelve periods, status in words. 2027 is a draft.* Open **2026**: the **Periods** tab lists them: *January to March Locked, April to November Closed, December Open.*
2. **Add a year** that overlaps 2026 (starts 1 July 2026): *the server refuses it, on the date field: "overlaps". The database refuses it too, even if two people save at the same moment: the test races two connections.*
3. Open **2027**: *it asks first; the server refuses a year whose periods leave a gap, and says so.* Open it, then open **January 2027** from the Periods tab, and choose it in the top bar: *the bar shows Open.* Close it, and then **Reopen**: *it asks for a reason in words, because the reason is kept in the activity log.* Type one.
4. Try to edit a **Closed** period: *Edit is switched off, with the reason: "A closed or locked period cannot be changed. Reopen it first."* Lock one: *only someone who may reopen locked periods can open it again, and that is a permission of its own.*
5. *Say: this is where a business module will post: a transaction goes to an Open period only, checked by the database as well, and a close waits for anything in flight.*

## 6. Everything that was done (6 minutes)

1. **Activity, Activity Log.** *Newest first; who, what, which record, which company, branch and period.* Filter by the period you just reopened: *exactly its entries.* Open the **Reopen** entry: *the reason, and who did it.* Open an **Update** entry: *old and new values side by side.* Press **History of this record**.
2. Open **User, Maya, Activity**: *what she has done.* Sign in as `sara.auditor` in the private window: *she can read the log and change nothing; she sees Northwind and Contoso. Lena, who has only Contoso, would not see a Northwind entry at all: not "forbidden", simply not there.*
3. *Say: the log is written in the same database transaction as the change; if the log service is down the change still happens and the entry arrives when it is back, once. Nobody, not even the database owner, can change or empty it. A test makes every kind of change and scans every stored row for passwords, hashes, tokens and keys: there are none.*
4. Optional, with the terminal: `kill $(cat .run/pids/audit.pid)`, make a change, start the Audit service again (`scripts/dev/run-all.sh`): *a banner on the Activity Log said it was behind; the entry arrives once.*

## 7. Making it yours (6 minutes)

1. **Settings, Theme.** Change the mode, the brand colour, the effects. *It applies at once; Save keeps it on this person's account, so it follows them to any device.* Choose a text colour almost the colour of the page: *the page says why it is refused, with the contrast ratio, and never paints it.* Press **Reset**: *always works.*
2. **Typography, Navbar, Sidebar, Layout.** Pick a font (each is shown in its own face, loaded only when chosen), collapse the sidebar to its icon rail, move it to the other side, fix or scroll the top bar, change the corner radius and the content width. *Each setting is a small, curated choice, so every combination looks deliberate.* Save a **custom theme** and apply it.
3. **Organization Defaults** (as `demo.admin`): set a default, **lock** it ("people cannot change this"), then look at the same page as `lena.viewer`: *"Set by your organization".* Text size and effects have no lock: *they are how some people can read the screen; an organization may set a default, never take the choice away.*
4. **Login Page**: change the headline, upload a logo: *a text file named `logo.png` is refused by its content, not its name.* Sign out and show the sign-in page.

## 8. How it is built, in two minutes

*One page, nothing to install on a server except the platform:* four processes, a gateway as the only public door, two databases. Show `scripts/test-all.sh` (thousands of tests), `docs/security-checklist.md`, and the forged request that is refused:

```bash
curl -ks -H "Authorization: Bearer <a token from the browser's network tab>" -H "X-Company-Id: 999999" https://localhost:7100/api/v1/administration/branches
# -> 403, "code": "context.company_not_authorized"
```

Questions the client still has to answer (plan, section 13): which operating system and where TLS ends, whether a role may differ per company, how long to keep the activity log, whether a second language and right-to-left are needed, and what Report and Settings hold inside Administration.
