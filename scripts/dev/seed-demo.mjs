#!/usr/bin/env node
// Seeds a demonstration organization through the platform's own API, as a person would do it in the application, so that every step is checked,
// logged and audited like real use: two companies, the branches of one of them, four roles with permissions, four people with their access, and
// a financial year with its periods in mixed states (locked, closed, open) beside a next year that is still a draft.
//
//   ERP_DEMO_PASSWORD='a password of at least 12 characters' node scripts/dev/seed-demo.mjs
//
// The platform must be running (scripts/dev/run-all.sh). The script makes its own administrator, `demo.admin` (the first one, `admin`, is never
// touched), with the migrator's development-only `create-user` command, and gives every demo person the one password you chose. It is safe to run
// again: whatever exists is found by its code and left as it is. Options: --base <url> (default https://localhost:7100), --no-settings.
//
// Development only: it talks to a local gateway whose certificate is the developer's, and it makes people with a password you give it.

import { spawnSync } from 'node:child_process';
import { dirname, resolve } from 'node:path';
import { fileURLToPath } from 'node:url';

const root = resolve(dirname(fileURLToPath(import.meta.url)), '../..');
const args = process.argv.slice(2);
const option = (name, fallback) => (args.includes(name) ? args[args.indexOf(name) + 1] : fallback);
const BASE = (option('--base', process.env.ERP_DEMO_BASE_URL ?? 'https://localhost:7100')).replace(/\/$/, '');
const WITH_SETTINGS = !args.includes('--no-settings');
const PASSWORD = process.env.ERP_DEMO_PASSWORD ?? '';

if (PASSWORD.length < 12) {
  console.error("Set ERP_DEMO_PASSWORD to a password of at least 12 characters: every demo person signs in with it.\n  ERP_DEMO_PASSWORD='...' node scripts/dev/seed-demo.mjs");
  process.exit(2);
}
if (/^https:\/\/(localhost|127\.0\.0\.1)(:\d+)?$/.test(BASE)) {
  // The developer certificate is not trusted by Node; this is a local gateway.
  process.env.NODE_TLS_REJECT_UNAUTHORIZED = '0';
} else if (!BASE.startsWith('http://localhost') && !BASE.startsWith('http://127.0.0.1')) {
  console.error(`This script seeds a development platform; ${BASE} is not a local address.`);
  process.exit(2);
}

const log = (message) => console.log(message);
let token = '';

class ApiFailure extends Error {
  constructor(status, body, method, path) {
    super(`${method} ${path} answered ${status}: ${body?.code ?? ''} ${body?.detail ?? body?.title ?? JSON.stringify(body)}`);
    this.status = status;
    this.body = body;
  }
}

async function api(method, path, { body, company, anonymous } = {}) {
  const headers = { 'Content-Type': 'application/json', 'X-Erp-Client': 'web', Origin: BASE };
  if (!anonymous) headers.Authorization = `Bearer ${token}`;
  if (company) headers['X-Company-Id'] = String(company);
  const response = await fetch(`${BASE}/api/v1${path}`, { method, headers, body: body === undefined ? undefined : JSON.stringify(body) });
  const text = await response.text();
  const parsed = text ? JSON.parse(text) : null;
  if (!response.ok) throw new ApiFailure(response.status, parsed, method, path);
  return parsed;
}

const sleep = (ms) => new Promise((done) => setTimeout(done, ms));

/** Asks until `ask` gives something that is not null or false: a company reaches Identity (and so the working context) a few seconds after it was made. */
async function until(what, ask, seconds = 60) {
  const deadline = Date.now() + seconds * 1000;
  for (;;) {
    const answer = await ask();
    if (answer) return answer;
    if (Date.now() > deadline) throw new Error(`Waited ${seconds} seconds for ${what}.`);
    await sleep(500);
  }
}

/** The development-only command of the migrator: makes or resets a person, with the password from the environment, never the command line. */
function migratorCreateUser(username, displayName, roles = [], allCompanies = false) {
  const argv = ['run', '--no-launch-profile', '--project', 'CompanyERP/Tools/CompanyERP.DbMigrator', '--', 'create-user', '--username', username, '--display-name', displayName, '--email', `${username}@example.test`];
  for (const role of roles) argv.push('--role', role);
  if (allCompanies) argv.push('--all-companies');
  const result = spawnSync('dotnet', argv, { cwd: root, env: { ...process.env, ERP_NEW_USER_PASSWORD: PASSWORD, DOTNET_ENVIRONMENT: 'Development' }, encoding: 'utf8' });
  if (result.status !== 0) throw new Error(`create-user ${username} failed:\n${result.stdout}${result.stderr}`);
}

async function signIn(username) {
  const answer = await api('POST', '/auth/login', { body: { usernameOrEmail: username, password: PASSWORD }, anonymous: true });
  token = answer.accessToken;
}

const items = (page) => page.items ?? page;

/** Finds a record by its code in a list that searches by code, or makes it. */
async function ensure(path, code, make, { company, key = 'code' } = {}) {
  const found = items(await api('GET', `${path}?search=${encodeURIComponent(code)}&status=all&pageSize=50`, { company })).find((row) => row[key]?.toLowerCase() === code.toLowerCase());
  if (found) return { record: found, made: false };
  return { record: await api('POST', path, { body: make(), company }), made: true };
}

// ---- The organization ------------------------------------------------------------------------------------------------------------------------------

const COMPANIES = [
  {
    code: 'NWT',
    name: 'Northwind Trading LLC',
    legalName: 'Northwind Trading Limited Liability Company',
    registrationNumber: 'DED-1048827',
    taxNumber: 'TRN-100234567890003',
    email: 'accounts@northwind.example',
    phone: '+971 4 555 0100',
    website: 'https://northwind.example',
    addressLine1: 'Sheikh Zayed Road, Tower 3',
    city: 'Dubai',
    countryCode: 'AE',
    timeZone: 'Asia/Dubai',
    branches: [
      { code: 'DXB', name: 'Dubai Head Office', city: 'Dubai', phone: '+971 4 555 0101', email: 'dubai@northwind.example' },
      { code: 'AUH', name: 'Abu Dhabi Branch', city: 'Abu Dhabi', phone: '+971 2 555 0102', email: 'abudhabi@northwind.example' },
    ],
  },
  {
    code: 'CTR',
    name: 'Contoso Retail Ltd',
    legalName: 'Contoso Retail Limited',
    email: 'hello@contoso-retail.example',
    city: 'London',
    countryCode: 'GB',
    timeZone: 'Europe/London',
    branches: [{ code: 'LON', name: 'London Store', city: 'London' }],
  },
];

/** The catalog's nodes by code, so that a role's grants name what exists. */
const ROLES = [
  {
    code: 'accountant',
    name: 'Accountant',
    description: 'Looks at the organization and runs the financial periods: opens, closes and reopens them. Cannot lock a period or reopen a locked one.',
    grants: [
      ['administration.basic.companies', 'view'],
      ['administration.basic.branches', 'view'],
      ['administration.basic.financial-management', 'view'],
      ['administration.basic.financial-management', 'open'],
      ['administration.basic.financial-management', 'close'],
      ['administration.basic.financial-management', 'reopen'],
      ['administration.activity.activity-logs', 'view'],
    ],
  },
  {
    code: 'branch-manager',
    name: 'Branch manager',
    description: 'Manages the branches of the company, and looks at the company and the people.',
    grants: [
      ['administration.basic.companies', 'view'],
      ['administration.basic.branches', 'all'],
      ['administration.basic.users', 'view'],
    ],
  },
  {
    code: 'auditor',
    name: 'Auditor',
    description: 'Reads everything, including the activity log, and changes nothing.',
    grants: [
      ['administration.basic', 'view'],
      ['administration.activity', 'view'],
    ],
  },
  {
    code: 'viewer',
    name: 'Viewer',
    description: 'Looks at the companies and branches.',
    grants: [
      ['administration.basic.companies', 'view'],
      ['administration.basic.branches', 'view'],
    ],
  },
];

const PEOPLE = [
  { username: 'maya.accountant', displayName: 'Maya Haddad', role: 'accountant', companies: [{ code: 'NWT', branches: 'all' }], start: { company: 'NWT', branch: 'DXB' } },
  { username: 'omar.manager', displayName: 'Omar Siddiqui', role: 'branch-manager', companies: [{ code: 'NWT', branches: ['DXB'] }], start: { company: 'NWT', branch: 'DXB' } },
  { username: 'sara.auditor', displayName: 'Sara Whitfield', role: 'auditor', companies: [{ code: 'NWT', branches: 'all' }, { code: 'CTR', branches: 'all' }], start: { company: 'NWT', branch: 'DXB' } },
  { username: 'lena.viewer', displayName: 'Lena Brandt', role: 'viewer', companies: [{ code: 'CTR', branches: 'all' }], start: { company: 'CTR', branch: 'LON' } },
];

const MONTHS = ['Locked', 'Locked', 'Locked', 'Closed', 'Closed', 'Closed', 'Closed', 'Closed', 'Closed', 'Closed', 'Closed', 'Open'];

async function main() {
  log('Making the demo administrator (demo.admin) ...');
  migratorCreateUser('demo.admin', 'Dana Demo', ['system-administrator'], true);
  await signIn('demo.admin');

  // Companies and their branches.
  const companyIds = {};
  const branchIds = {};
  for (const spec of COMPANIES) {
    const { branches, ...fields } = spec;
    const { record, made } = await ensure('/administration/companies', spec.code, () => ({ ...fields, isActive: true }));
    companyIds[spec.code] = record.id;
    log(`${made ? 'Made' : 'Found'} company ${spec.code} (${spec.name})`);
    await until(`${spec.code} to reach the working context`, async () => (await api('GET', '/me/working-context')).companies.some((c) => c.id === record.id));
    for (const branch of branches) {
      const made = await ensure('/administration/branches', branch.code, () => ({ ...branch, countryCode: spec.countryCode, isActive: true }), { company: record.id });
      branchIds[`${spec.code}/${branch.code}`] = made.record.id;
      log(`  ${made.made ? 'Made' : 'Found'} branch ${branch.code} (${branch.name})`);
    }
  }
  // Branches reach Identity a moment after they are made; a person's access names them.
  await until('the branches to reach Identity', async () => {
    const options = await Promise.all(Object.entries(companyIds).map(([, id]) => api('GET', `/me/working-context/options?companyId=${id}`)));
    return options.every((option, index) => option.branches.length >= COMPANIES[index].branches.length);
  });

  // Roles and what they grant.
  const roleIds = {};
  for (const role of ROLES) {
    const { record, made } = await ensure('/administration/roles', role.code, () => ({ code: role.code, name: role.name, description: role.description }));
    roleIds[role.code] = record.id;
    const current = await api('GET', `/administration/roles/${record.id}/permissions`);
    if (made || current.grants.length === 0) {
      await api('PUT', `/administration/roles/${record.id}/permissions`, { body: { version: current.version, grants: role.grants.map(([node, action]) => ({ node, action })) } });
    }
    log(`${made ? 'Made' : 'Found'} role ${role.name}`);
  }

  // People: made with the migrator (so they do not have to change the password for a demonstration), given a role there, and given their companies here.
  for (const person of PEOPLE) {
    migratorCreateUser(person.username, person.displayName, [person.role]);
    const listed = items(await api('GET', `/administration/users?search=${encodeURIComponent(person.username)}&status=all`)).find((u) => u.username === person.username);
    const access = await api('GET', `/administration/users/${listed.id}/access`);
    const companies = person.companies.map((entry) => {
      const company = COMPANIES.find((c) => c.code === entry.code);
      return entry.branches === 'all'
        ? { companyId: companyIds[entry.code], allBranches: true, branchIds: [] }
        : { companyId: companyIds[entry.code], allBranches: false, branchIds: entry.branches.map((code) => branchIds[`${company.code}/${code}`]) };
    });
    await api('PUT', `/administration/users/${listed.id}/access`, {
      body: {
        version: access.version,
        roleIds: [roleIds[person.role]],
        companies,
        defaultCompanyId: companyIds[person.start.company],
        defaultBranchId: person.start.branch ? branchIds[`${person.start.company}/${person.start.branch}`] : null,
      },
    });
    log(`Set up ${person.displayName} (${person.username}), ${person.role}`);
  }

  // The financial year of Northwind: twelve periods in mixed states, and next year still a draft. A company is made with the calendar year that holds today, Open, and
  // its current period Open (see docs/adr/0036), so the year is usually there already; what is left to do is to bring the earlier months to the states the demonstration shows.
  const nwt = companyIds.NWT;
  await api('PUT', '/me/working-context', { body: { companyId: nwt } });
  const year = (await ensure('/administration/financial-years', 'FY2026', () => ({ code: 'FY2026', name: 'Financial year 2026', startDate: '2026-01-01', endDate: '2026-12-31', isActive: true, periodPattern: 'monthly' }), { company: nwt })).record;
  const detail = await api('GET', `/administration/financial-years/${year.id}`, { company: nwt });
  if (detail.status === 'Draft') {
    await api('POST', `/administration/financial-years/${year.id}/open`, { company: nwt });
  }
  const periods = items(await api('GET', `/administration/financial-periods?financialYearId=${year.id}&pageSize=200&sortBy=sequenceNumber&sortDirection=asc`, { company: nwt }));
  let moved = 0;
  for (const [index, period] of periods.entries()) {
    const target = MONTHS[index];
    let status = period.status;
    // Forward only, one step at a time: Draft, Open, Closed, Locked. A month that is already where the demonstration wants it is left alone.
    if (status === 'Draft') { await api('POST', `/administration/financial-periods/${period.id}/open`, { company: nwt }); status = 'Open'; moved++; }
    if (status === 'Open' && (target === 'Closed' || target === 'Locked')) { await api('POST', `/administration/financial-periods/${period.id}/close`, { company: nwt }); status = 'Closed'; moved++; }
    if (status === 'Closed' && target === 'Locked') { await api('POST', `/administration/financial-periods/${period.id}/lock`, { company: nwt }); moved++; }
  }
  log(moved > 0 ? 'Set financial year 2026: January to March locked, April to November closed, December open' : 'Found financial year 2026');
  // Northwind's own choice, so that the first thing anybody sees is Dubai in December 2026, open: the branch, and the period that holds today.
  const december = items(await api('GET', `/administration/financial-periods?financialYearId=${year.id}&pageSize=200&sortBy=sequenceNumber&sortDirection=asc`, { company: nwt }))[11];
  await api('PUT', '/me/working-context', { body: { companyId: nwt, branchId: branchIds['NWT/DXB'], financialPeriodId: december.id } });

  const next = await ensure('/administration/financial-years', 'FY2027', () => ({ code: 'FY2027', name: 'Financial year 2027', startDate: '2027-01-01', endDate: '2027-12-31', isActive: true, periodPattern: 'monthly' }), { company: nwt });
  log(`${next.made ? 'Made' : 'Found'} financial year 2027 (a draft, with its twelve periods)`);

  // What the organization looks like to everybody who signs in (Stage 8): the brand colour, and a sign-in page that says whose it is.
  if (WITH_SETTINGS) {
    try {
      const defaults = await api('GET', '/settings/organization-defaults');
      if (!defaults.settings || !Object.keys(defaults.settings).length) {
        await api('PUT', '/settings/organization-defaults', { body: { settings: { 'appearance.primary': { value: '#0f766e', locked: false } } } });
      }
      const page = await api('GET', '/settings/login-page');
      await api('PUT', '/settings/login-page', {
        body: {
          headline: page.headline ?? 'Northwind Trading',
          message: page.message ?? 'Sign in to run the company: people, branches, financial periods and everything that was done.',
          accentColor: page.accentColor ?? '#0f766e',
          backgroundColor: page.backgroundColor ?? null,
          logoAssetId: page.logoAssetId ?? null,
          backgroundAssetId: page.backgroundAssetId ?? null,
        },
      });
      log("Set the organization's brand colour and the sign-in page's words");
    } catch (error) {
      log(`The appearance settings were not set (${error.message})`);
    }
  }

  log('');
  log(`Done. Sign in at ${BASE.replace(':7100', ':4200').replace('https://', 'http://')} (the development server) or at ${BASE} (a production build), with the password you chose, as:`);
  log('  demo.admin        everything, every company (Dana Demo)');
  for (const person of PEOPLE) log(`  ${person.username.padEnd(17)} ${person.role} (${person.displayName})`);
}

main().catch((error) => {
  console.error(`\nThe demo data could not be made: ${error.message}`);
  process.exit(1);
});
