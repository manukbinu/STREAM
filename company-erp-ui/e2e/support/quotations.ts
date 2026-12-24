import { expect, request, type Page } from '@playwright/test';
import { unique } from './administration';
import { USERS, testPassword } from './users';

const BASE_URL = process.env['E2E_BASE_URL'] ?? 'http://localhost:4200';

interface Made {
  readonly id: number;
  readonly number: string;
  readonly version: number;
}

/** Asks the API for something, as the administrator, in the company and the branch the page is working in. A refusal fails the test, with the server's words. */
type Ask = <T = Made>(method: 'get' | 'post' | 'put', path: string, data?: unknown) => Promise<T>;

/** An RFQ that suppliers have answered, and how each of them is called on screen. */
export interface QuotedRfq {
  readonly id: number;
  readonly number: string;
  readonly suppliers: readonly string[];
}

/** One whose prices have been compared too: the lowest is selected for every item. */
export interface ComparedRfq extends QuotedRfq {
  readonly comparison: Made;
}

/** One whose cost sheet is approved too: the unit price of an item is what it costs and 10% of profit. */
export interface CostedRfq extends ComparedRfq {
  readonly costSheet: Made;
}

/** Things are made through the API where the screens that make them are not what a test is about. */
async function asAdministrator<T>(page: Page, work: (ask: Ask) => Promise<T>): Promise<T> {
  const working = await page.evaluate(() => JSON.parse(sessionStorage.getItem('erp.context') ?? '{}') as { companyId?: number; branchId?: number });
  expect(working.companyId, 'the company the page is working in').toBeTruthy();
  expect(working.branchId, 'the branch the page is working in').toBeTruthy();

  const api = await request.newContext({ baseURL: BASE_URL, ignoreHTTPSErrors: true, extraHTTPHeaders: { 'X-Erp-Client': 'web', Origin: BASE_URL } });
  try {
    const login = await api.post('/api/v1/auth/login', { data: { usernameOrEmail: USERS.administrator.username, password: testPassword() } });
    expect(login.ok(), 'the administrator can sign in').toBe(true);
    const headers = {
      Authorization: `Bearer ${((await login.json()) as { accessToken: string }).accessToken}`,
      'X-Company-Id': String(working.companyId),
      'X-Branch-Id': String(working.branchId),
    };
    return await work(async <T = Made>(method: 'get' | 'post' | 'put', path: string, data?: unknown) => {
      const response = await api[method](`/api/v1${path}`, { headers, ...(data === undefined ? {} : { data }) });
      expect(response.ok(), `${method.toUpperCase()} ${path}: ${response.status()} ${response.ok() ? '' : await response.text()}`).toBe(true);
      return (await response.json()) as T;
    });
  } finally {
    await api.dispose();
  }
}

/**
 * Makes an approved RFQ of made-up items, with what made-up suppliers ask for them, in the company and the branch the page is working in. A row of `prices` is an item (of which 10 are asked for) and
 * each place in it a supplier, in US dollars, so that no exchange rate is needed; null is an item the supplier gives no price for. Nobody is written to: the quotations are typed in, as ones that came
 * by telephone.
 */
export const addQuotedRfq = (page: Page, prices: readonly (readonly (number | null)[])[]): Promise<QuotedRfq> => asAdministrator(page, (ask) => quote(ask, prices));

/** The same, with the price comparison completed: what an item costs is the lowest price in its row. */
export const addComparedRfq = (page: Page, prices: readonly (readonly (number | null)[])[]): Promise<ComparedRfq> =>
  asAdministrator(page, (ask) => compare(ask, prices));

/** The same, with an approved cost sheet: what a proposal is made of. */
export const addCostedRfq = (page: Page, prices: readonly (readonly (number | null)[])[]): Promise<CostedRfq> =>
  asAdministrator(page, async (ask) => {
    const rfq = await compare(ask, prices);
    const settings = await ask<Made & { approverRoleId: number }>('get', '/operations/rfq-settings');
    await ask('put', '/operations/rfq-settings', { approverRoleId: settings.approverRoleId, costSheetApproverRoleId: settings.approverRoleId, version: settings.version });
    const draft = await ask<Made & { figures: { items: { key: string }[] } }>('post', '/operations/cost-sheets', { rfqId: rfq.id });
    const input = { profitPercent: 10, charges: [], rates: [], remarks: null, items: draft.figures.items.map(({ key }) => ({ key, profitPercent: null, charges: [] })) };
    const { stamp } = await ask<{ stamp: string }>('post', `/operations/cost-sheets/${draft.id}/preview`, input);
    const submitted = await ask('post', `/operations/cost-sheets/${draft.id}/submit`, { ...input, version: draft.version, stamp });
    return { ...rfq, costSheet: await ask('post', `/operations/cost-sheets/${draft.id}/approve`, { version: submitted.version }) };
  });

async function compare(ask: Ask, prices: readonly (readonly (number | null)[])[]): Promise<ComparedRfq> {
  const rfq = await quote(ask, prices);
  const { id, version, figures } = await ask<Made & { figures: { currency: string; stamp: string } }>('post', '/operations/price-comparisons', { rfqId: rfq.id });
  const comparison = await ask('post', `/operations/price-comparisons/${id}/complete`, { version, currency: figures.currency, stamp: figures.stamp, acknowledged: true });
  return { ...rfq, comparison };
}

async function quote(ask: Ask, prices: readonly (readonly (number | null)[])[]): Promise<QuotedRfq> {
  const roles = await ask<{ items: { id: number; code: string }[] }>('get', '/administration/roles?search=system-administrator&status=all&pageSize=50');
  const settings = await ask('get', '/operations/rfq-settings');
  await ask('put', '/operations/rfq-settings', { approverRoleId: roles.items.find((role) => role.code === 'system-administrator')?.id, version: settings.version });

  const customer = await ask('post', '/operations/customers', { code: unique('C'), name: 'Example Gas Operations' });
  const unit = await ask('post', '/procurement/units-of-measure', { code: 'EA', name: 'Each' });
  const categories = await ask<{ id: number; isManufacturer: boolean }[]>('get', '/operations/supplier-categories/options');
  const maker = await ask('post', '/operations/suppliers', { code: unique('M'), name: 'Example Works', activeFrom: '2026-01-01', supplierCategoryId: categories.find((category) => category.isManufacturer)?.id });

  const suppliers: { id: number; label: string }[] = [];
  for (const [at] of prices[0].entries()) {
    const code = unique(`S${at + 1}`);
    const name = `Example Supplier ${at + 1}`;
    suppliers.push({ id: (await ask('post', '/operations/suppliers', { code, name, activeFrom: '2026-01-01', manufacturerIds: [maker.id] })).id, label: `${code} · ${name}` });
  }

  const lines = [];
  for (const [at] of prices.entries()) {
    const partNumber = `EX-${at + 1}`;
    const item = await ask('post', '/procurement/items', { code: unique('I'), name: `Example item ${at + 1}`, unitId: unit.id, manufacturers: [{ manufacturerId: maker.id, partNumber }] });
    lines.push({ description: `Example item ${at + 1}`, quantity: 10, itemId: item.id, unitId: unit.id, manufacturerName: 'Example Works', partNumber, customerLineReference: String((at + 1) * 10) });
  }
  const draft = await ask('post', '/operations/rfqs', { customerId: customer.id, customerRfqNumber: '6000000001', title: 'Example items', currency: 'USD', lines });
  await ask('post', `/operations/rfqs/${draft.id}/submit`, { version: draft.version });
  const rfq = await ask('post', `/operations/rfqs/${draft.id}/approve`);

  for (const [at, supplier] of suppliers.entries()) {
    const start = await ask<{ lines: { rfqLineId: number }[] }>('get', `/operations/supplier-quotations/draft?rfqId=${rfq.id}&supplierId=${supplier.id}`);
    await ask('post', '/operations/supplier-quotations', {
      rfqId: rfq.id,
      supplierId: supplier.id,
      lines: start.lines.map((line, item) => ({ rfqLineId: line.rfqLineId, ...(prices[item][at] === null ? {} : { unitPrice: prices[item][at], currency: 'USD', deliveryDays: 14 }) })),
    });
  }
  return { id: rfq.id, number: rfq.number, suppliers: suppliers.map((supplier) => supplier.label) };
}
