import { request, type APIRequestContext } from '@playwright/test';
import { USERS } from './users';

const BASE_URL = process.env['E2E_BASE_URL'] ?? 'http://localhost:4200';
const BASE_CODE = 'E2E-BASE';

interface Company {
  readonly id: number;
  readonly code: string;
}

/** Asks until `ask` says yes: a company reaches Identity (and so the working context) a few seconds after it was added. */
async function until(what: string, ask: () => Promise<boolean>, seconds = 40): Promise<void> {
  const deadline = Date.now() + seconds * 1000;
  while (Date.now() < deadline) {
    if (await ask()) {
      return;
    }
    await new Promise((resolve) => setTimeout(resolve, 500));
  }
  throw new Error(`Waited ${seconds} seconds for ${what}. Is the platform running (scripts/dev/run-all.sh)?`);
}

/**
 * A person who may use several companies and has not chosen one is asked "Where are you working?" at every sign-in until they do, and the server
 * then remembers it. The tests all sign in as one administrator, who ends up with many companies (the tests add them), so the setup makes them a
 * returning person: one company that always exists, chosen and remembered. A test that wants the question uses a person who has never chosen.
 * The real administrator is never touched.
 */
export async function rememberBaseCompany(password: string): Promise<void> {
  const api: APIRequestContext = await request.newContext({ baseURL: BASE_URL, ignoreHTTPSErrors: true, extraHTTPHeaders: { 'X-Erp-Client': 'web', Origin: BASE_URL } });
  try {
    const login = await api.post('/api/v1/auth/login', { data: { usernameOrEmail: USERS.administrator.username, password } });
    if (!login.ok()) {
      throw new Error(`The setup could not sign ${USERS.administrator.username} in (${login.status()}). Is the platform running (scripts/dev/run-all.sh)?`);
    }
    const headers = { Authorization: `Bearer ${(await login.json()).accessToken as string}` };

    const found = await api.get('/api/v1/administration/companies', { headers, params: { search: BASE_CODE, status: 'all', pageSize: 50 } });
    let company = ((await found.json()).items as Company[] | undefined)?.find((candidate) => candidate.code === BASE_CODE);
    if (!company) {
      const created = await api.post('/api/v1/administration/companies', { headers, data: { code: BASE_CODE, name: 'E2E Base Company', isActive: true } });
      if (!created.ok()) {
        throw new Error(`The setup could not add the base company (${created.status()}): ${await created.text()}`);
      }
      company = (await created.json()) as Company;
    }

    const chosen = company.id;
    await until('the base company to reach the working context', async () => {
      const context = await api.get('/api/v1/me/working-context', { headers });
      return context.ok() && ((await context.json()).companies as Company[]).some((candidate) => candidate.id === chosen);
    });
    const remembered = await api.put('/api/v1/me/working-context', { headers, data: { companyId: chosen } });
    if (!remembered.ok()) {
      throw new Error(`The setup could not choose the base company (${remembered.status()}): ${await remembered.text()}`);
    }

    // With a branch still to choose the application asks for it as well, so the setup chooses the first, adding one to a company that has none.
    if (((await remembered.json()).missing as string[]).includes('branch')) {
      const branches = async (): Promise<Company[]> => {
        const options = await api.get('/api/v1/me/working-context/options', { headers, params: { companyId: chosen } });
        return options.ok() ? ((await options.json()).branches as Company[]) : [];
      };

      if ((await branches()).length === 0) {
        const created = await api.post('/api/v1/administration/branches', { headers: { ...headers, 'X-Company-Id': String(chosen) }, data: { code: BASE_CODE, name: 'E2E Base Branch', isActive: true } });
        if (!created.ok()) {
          throw new Error(`The setup could not add a branch to the base company (${created.status()}): ${await created.text()}`);
        }
      }

      // Like a company, a new branch takes a few seconds to reach the working context.
      await until('a branch of the base company to be chosen', async () => {
        const branch = (await branches())[0];
        return branch !== undefined && (await api.put('/api/v1/me/working-context', { headers, data: { companyId: chosen, branchId: branch.id } })).ok();
      });
    }
  } finally {
    await api.dispose();
  }
}
