#!/usr/bin/env node
// Loads customers into one branch through the platform's own API, so that every row is checked and logged like one typed in, together with the
// starter entries of the Payment Schedule and Document Type lists. Safe to run again: what exists is found by its ID or name and left as it is.
//
//   ERP_USERNAME=... ERP_PASSWORD=... node scripts/ops/import-customers.mjs --company STREAM --branch "Stream Energy"
//
// The platform must be running (scripts/dev/run-all.sh), and the person who signs in needs to be able to add customers and the two lists.
// Options: --file <json> (default .run/import/customers.json, an array of {"code", "name", "taxNumber"}), --base <url> (default
// https://localhost:7100), --no-starters. The company and the branch are named by their code or their name.

import { readFileSync } from 'node:fs';
import { dirname, resolve } from 'node:path';
import { fileURLToPath } from 'node:url';

const root = resolve(dirname(fileURLToPath(import.meta.url)), '../..');
const args = process.argv.slice(2);
const option = (name, fallback) => (args.includes(name) ? args[args.indexOf(name) + 1] : fallback);
const BASE = option('--base', 'https://localhost:7100').replace(/\/$/, '');
const FILE = resolve(root, option('--file', '.run/import/customers.json'));
const COMPANY = option('--company');
const BRANCH = option('--branch');
const { ERP_USERNAME: username, ERP_PASSWORD: password } = process.env;

if (!username || !password || !COMPANY || !BRANCH) {
  console.error('Usage: ERP_USERNAME=... ERP_PASSWORD=... node scripts/ops/import-customers.mjs --company <code or name> --branch <code or name>');
  process.exit(2);
}
if (/^https:\/\/(localhost|127\.0\.0\.1)(:\d+)?$/.test(BASE)) {
  // The developer certificate is not trusted by Node; this is a local gateway.
  process.env.NODE_TLS_REJECT_UNAUTHORIZED = '0';
}

const PAYMENT_SCHEDULES = [
  { name: 'Advance', shortName: 'ADV', days: 0 },
  { name: '30 Days', shortName: '30D', days: 30 },
  { name: '45 Days', shortName: '45D', days: 45 },
  { name: '60 Days', shortName: '60D', days: 60 },
  { name: '90 Days', shortName: '90D', days: 90 },
];
const DOCUMENT_TYPES = ['Trade licence', 'TRN certificate', 'Contract', 'NDA', 'Vendor registration', 'Signatory ID'].map((name) => ({ name }));

let token = '';
let session = '';
let where = {};

async function api(method, path, body) {
  const headers = { 'Content-Type': 'application/json', 'X-Erp-Client': 'web', Origin: BASE, ...where };
  if (token) headers.Authorization = `Bearer ${token}`;
  if (session) headers.Cookie = session;
  const response = await fetch(`${BASE}/api/v1${path}`, { method, headers, body: body === undefined ? undefined : JSON.stringify(body) });
  const text = await response.text();
  let parsed = null;
  try {
    parsed = text ? JSON.parse(text) : null;
  } catch {
    // Not JSON (a proxy's own error page): the status says enough.
  }
  if (!response.ok) {
    const fields = Object.entries(parsed?.errors ?? {}).map(([field, messages]) => `${field}: ${[messages].flat().join(' ')}`);
    const error = new Error(`${method} ${path} answered ${response.status}: ${fields.join('; ') || parsed?.detail || parsed?.title || text.slice(0, 200)}`);
    error.code = parsed?.code;
    throw error;
  }
  const cookies = response.headers.getSetCookie();
  if (cookies.length > 0) session = cookies.map((cookie) => cookie.split(';')[0]).join('; ');
  return parsed;
}

/** Every row of a list, page by page. */
async function everything(path) {
  const rows = [];
  for (let page = 1; ; page++) {
    const answer = await api('GET', `${path}?status=all&pageSize=200&page=${page}`);
    rows.push(...answer.items);
    if (answer.items.length === 0 || rows.length >= answer.totalCount) return rows;
  }
}

/** Adds the entries that are not there yet, told apart by `key`. Says what it did and returns how many could not be added. */
async function load(label, path, entries, key, takenCode) {
  const existing = new Set((await everything(path)).map((row) => row[key].toLowerCase()));
  let added = 0;
  let skipped = 0;
  const failed = [];
  for (const entry of entries) {
    if (existing.has(entry[key].toLowerCase())) {
      skipped++;
      continue;
    }
    try {
      await api('POST', path, { ...entry, isActive: true });
      added++;
    } catch (error) {
      // Another branch already has it, where each branch sees only its own.
      if (error.code === takenCode) skipped++;
      else failed.push(`${entry[key]}: ${error.message}`);
    }
  }
  console.log(`${label}: ${added} added, ${skipped} already there${failed.length > 0 ? `, ${failed.length} failed` : ''}`);
  for (const line of failed) console.log(`  ${line}`);
  return failed.length;
}

const named = (list, wanted, what) => {
  const found = list.find((item) => [item.code, item.name].some((value) => value?.toLowerCase() === wanted.toLowerCase()));
  if (!found) throw new Error(`There is no ${what} "${wanted}". There are: ${list.map((item) => item.name).join(', ')}`);
  return found;
};

async function main() {
  const customers = JSON.parse(readFileSync(FILE, 'utf8')).map(({ code, name, taxNumber }) => ({ code, name, taxNumber }));

  token = (await api('POST', '/auth/login', { usernameOrEmail: username, password })).accessToken;
  try {
    const company = named((await api('GET', '/me/working-context')).companies, COMPANY, 'company');
    const branch = named((await api('GET', `/me/working-context/options?companyId=${company.id}`)).branches, BRANCH, 'branch');
    where = { 'X-Company-Id': String(company.id), 'X-Branch-Id': String(branch.id) };
    console.log(`Loading into ${company.name}, ${branch.name}`);

    let failures = 0;
    if (!args.includes('--no-starters')) {
      failures += await load('Payment schedules', '/operations/payment-schedules', PAYMENT_SCHEDULES, 'name', 'payment_schedule.name_taken');
      failures += await load('Document types', '/operations/document-types', DOCUMENT_TYPES, 'name', 'document_type.name_taken');
    }
    failures += await load('Customers', '/operations/customers', customers, 'code', 'customer.code_taken');
    process.exitCode = failures > 0 ? 1 : 0;
  } finally {
    where = {};
    await api('POST', '/auth/logout').catch(() => undefined);
  }
}

main().catch((error) => {
  console.error(error.message);
  process.exitCode = 1;
});
