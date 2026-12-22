import { signal } from '@angular/core';
import { TestBed } from '@angular/core/testing';
import { Router, provideRouter } from '@angular/router';
import { ApiError, AuthService, WorkingContextStore } from '@erp/core';
import { PERMISSION_CHECKER } from '@erp/ui';
import { NEVER, of, throwError } from 'rxjs';
import { beforeEach, vi } from 'vitest';
import { expectNoAxeViolations } from '../../../testing/axe';
import { buttonByName, headingText, textOf } from '../../../testing/dom';
import { DashboardPage } from './dashboard';
import { DashboardApi } from './dashboard-api';
import type { DashboardSummary } from './dashboard-models';

const SUMMARY: DashboardSummary = {
  rfqs: {
    draft: 3,
    submitted: 2,
    returned: 0,
    approved: 1,
    sent: 4,
    awaitingMyApproval: 2,
    latest: [
      { id: 12, number: 'RFQ-26-00012', status: 'submitted', customerCode: 'CUS-001', customerName: 'Gulf Gas', title: 'Pumps and seals', createdAt: '2026-12-17T08:04:08+00:00' },
      { id: 11, number: 'RFQ-26-00011', status: 'draft', customerCode: 'CUS-002', customerName: 'Desert Power', title: null, createdAt: '2026-12-16T10:00:00+00:00' },
    ],
  },
  customers: { total: 84, active: 81 },
  suppliers: {
    total: 8063,
    active: 8063,
    manufacturers: 5681,
    manufacturerCategoryId: 9,
    withoutCountry: 2383,
    byCountry: [
      { code: 'CN', name: 'China', count: 897 },
      { code: 'IN', name: 'India', count: 726 },
      { code: 'US', name: 'United States', count: 587 },
      { code: 'GB', name: 'United Kingdom', count: 538 },
      { code: 'IT', name: 'Italy', count: 502 },
      { code: 'AE', name: 'United Arab Emirates', count: 416 },
      { code: 'DE', name: 'Germany', count: 332 },
      { code: 'KR', name: 'South Korea', count: 240 },
      { code: 'FR', name: 'France', count: 175 },
      { code: 'NL', name: 'Netherlands', count: 141 },
    ],
    withoutCategory: 2382,
    byCategory: [{ id: 9, name: 'Manufacturer', count: 5681 }],
  },
  items: {
    total: 1331,
    active: 1331,
    mainGroups: 24,
    subGroups: 157,
    withSuppliers: 1184,
    withManufacturers: 1163,
    withoutGroup: 0,
    byMainGroup: [
      { id: 14, number: '14', description: 'MECHANICAL', count: 372 },
      { id: 32, number: '32', description: 'ELECTRICAL', count: 136 },
    ],
  },
  growth: {
    days: [
      { date: '2026-12-14', customers: 84, suppliers: 922, items: 9 },
      { date: '2026-12-15', customers: 84, suppliers: 8063, items: 1310 },
      { date: '2026-12-16', customers: 84, suppliers: 8063, items: 1331 },
      { date: '2026-12-17', customers: 84, suppliers: 8063, items: 1331 },
    ],
  },
};

const NOTHING: DashboardSummary = { rfqs: null, customers: null, suppliers: null, items: null, growth: null };

describe('DashboardPage', () => {
  const summary = vi.fn<DashboardApi['summary']>();
  const requestSelection = vi.fn();
  const allowed = signal<readonly string[] | 'all'>('all');
  const selection = signal({ companyId: 1 as number | null, branchId: 5 as number | null, yearId: null, periodId: null });
  const branch = signal<{ id: number; name: string } | null>({ id: 5, name: 'Stream Energy' });
  const load = signal<'loading' | 'ready' | 'empty' | 'error'>('ready');

  beforeEach(() => {
    allowed.set('all');
    selection.set({ companyId: 1, branchId: 5, yearId: null, periodId: null });
    branch.set({ id: 5, name: 'Stream Energy' });
    load.set('ready');
    summary.mockReset().mockReturnValue(of(SUMMARY));
    requestSelection.mockReset();
    configure();
  });

  function configure(): void {
    TestBed.configureTestingModule({
      providers: [
        provideRouter([]),
        { provide: DashboardApi, useValue: { summary } },
        { provide: PERMISSION_CHECKER, useValue: { can: (code: string) => allowed() === 'all' || allowed().includes(code) } },
        { provide: AuthService, useValue: { user: () => ({ displayName: 'Maya Haddad' }) } },
        {
          provide: WorkingContextStore,
          useValue: {
            selection,
            key: () => `${selection().companyId ?? ''}/${selection().branchId ?? ''}/`,
            company: () => (selection().companyId === null ? null : { id: 1, name: 'STREAM' }),
            branch,
            view: () => ({ load: load() }),
            requestSelection,
          },
        },
      ],
    });
  }

  async function open() {
    const fixture = TestBed.createComponent(DashboardPage);
    fixture.detectChanges();
    await fixture.whenStable();
    fixture.detectChanges();
    const element = fixture.nativeElement as HTMLElement;
    return {
      fixture,
      element,
      tiles: () => [...element.querySelectorAll<HTMLElement>('.tiles erp-stat-tile')].map((tile) => textOf(tile)),
      links: (selector: string) => [...element.querySelectorAll<HTMLAnchorElement>(selector)].map((link) => link.getAttribute('href')),
      card: (heading: string) => [...element.querySelectorAll<HTMLElement>('erp-card')].find((card) => headingText(card, 2) === heading),
    };
  }

  it('is the dashboard, and greets the person with whose figures these are', async () => {
    const { element } = await open();

    expect(headingText(element)).toBe('Dashboard');
    expect(textOf(element)).toContain('Welcome back, Maya Haddad. Here is where STREAM stands today.');
  });

  it('leads with a figure for each list, each a link to the list it counts', async () => {
    const { tiles, links } = await open();

    expect(tiles()).toEqual([
      'RFQs in progress 6 2 waiting for your approval',
      'Customers 84 81 active',
      'Suppliers 8,063 5,681 manufacturers',
      'Items 1,331 In 24 main groups and 157 sub groups',
    ]);
    expect(links('.tiles a')).toEqual(['/operations/rfqs', '/operations/customers', '/operations/suppliers', '/procurement/items']);
  });

  it('shows where the RFQs stand, each stage a link to the list of exactly those', async () => {
    const { element, links, card } = await open();
    const rfqs = card('RFQs') as HTMLElement;

    expect(textOf(rfqs)).toContain('The requests for quotation of Stream Energy, by where they stand.');
    expect([...rfqs.querySelectorAll('.stages erp-stat-tile')].map((stage) => textOf(stage))).toEqual([
      'Draft 3',
      'Waiting for approval 2',
      'Returned 0',
      'Approved 1',
      'Sent to suppliers 4',
    ]);
    expect(links('.stages a')).toEqual([
      '/operations/rfqs?status=draft',
      '/operations/rfqs?status=submitted',
      '/operations/rfqs?status=returned',
      '/operations/rfqs?status=approved',
      '/operations/rfqs?status=sent',
    ]);
    expect(textOf(element)).not.toContain('No RFQs yet');
  });

  it('says whose RFQs they are when no branch is chosen', async () => {
    branch.set(null);
    const { card } = await open();

    expect(textOf(card('RFQs')!)).toContain('The requests for quotation of the branches you work in, by where they stand.');
  });

  it('tells an approver how many RFQs wait for them, and takes them there', async () => {
    const { card } = await open();
    const navigate = vi.spyOn(TestBed.inject(Router), 'navigate').mockResolvedValue(true);

    expect(textOf(card('RFQs')!)).toContain('2 RFQs are waiting for your approval.');
    buttonByName(card('RFQs')!, 'Review').click();

    expect(navigate).toHaveBeenCalledWith(['/operations/rfqs'], { queryParams: { status: 'submitted' } });
  });

  it('says nothing about approval to a person nobody is waiting for', async () => {
    summary.mockReturnValue(of({ ...SUMMARY, rfqs: { ...SUMMARY.rfqs!, awaitingMyApproval: 0 } }));
    const { element, tiles } = await open();

    expect(textOf(element)).not.toContain('waiting for your approval');
    expect(tiles()[0]).toBe('RFQs in progress 6 4 sent to suppliers');
  });

  it('lists the RFQs made last, each opening over the RFQ list, with its customer and where it stands', async () => {
    const { card, links } = await open();
    const rows = [...card('RFQs')!.querySelectorAll('tbody tr')].map((row) => textOf(row));

    expect(rows[0]).toContain('RFQ-26-00012');
    expect(rows[0]).toContain('CUS-001 — Gulf Gas');
    expect(rows[0]).toContain('Pumps and seals');
    expect(rows[0]).toContain('Waiting for approval');
    expect(rows[1]).toContain('RFQ-26-00011');
    expect(rows[1]).toContain('Draft');
    expect(links('tbody a')).toEqual(['/operations/rfqs?view=12', '/operations/rfqs?view=11']);
  });

  it('says so, in one place, when there are no RFQs yet', async () => {
    summary.mockReturnValue(of({ ...SUMMARY, rfqs: { draft: 0, submitted: 0, returned: 0, approved: 0, sent: 0, awaitingMyApproval: 0, latest: [] } }));
    const { card, tiles } = await open();
    const rfqs = card('RFQs') as HTMLElement;
    const navigate = vi.spyOn(TestBed.inject(Router), 'navigate').mockResolvedValue(true);

    expect(tiles()[0]).toBe('RFQs in progress 0 None yet');
    expect(textOf(rfqs)).toContain('No RFQs yet');
    expect(rfqs.querySelector('.stages')).toBeNull();
    expect(rfqs.querySelector('erp-data-table')).toBeNull();

    buttonByName(rfqs, 'Open RFQs').click();
    expect(navigate).toHaveBeenCalledWith(['/operations/rfqs'], { queryParams: undefined });
  });

  it('ranks the main groups by their items, each a link to the items of that group', async () => {
    const { card, links } = await open();
    const groups = card('Items by main group') as HTMLElement;

    expect([...groups.querySelectorAll('.row')].map((row) => textOf(row))).toEqual(['14 MECHANICAL 372 items', '32 ELECTRICAL 136 items']);
    expect(links('erp-bar-list[label="Items by main group"] a')).toEqual(['/procurement/items?productGroupId=14', '/procurement/items?productGroupId=32']);
    expect(groups.querySelector('.caption')).toBeNull();
  });

  it('ranks the countries by their suppliers, shows the first eight and says in words what it leaves out', async () => {
    const { card, links } = await open();
    const countries = card('Suppliers by country') as HTMLElement;
    const rows = [...countries.querySelectorAll('.row')].map((row) => textOf(row));

    expect(rows.length).toBe(8);
    expect(rows[0]).toBe('China 897 suppliers');
    expect(rows[7]).toBe('South Korea 240 suppliers');
    expect(textOf(countries.querySelector('.caption')!)).toBe('And 2 more countries with 316 suppliers. 2,383 suppliers have no country set.');
    expect(links('erp-bar-list[label="Suppliers by country"] a')[0]).toBe('/operations/suppliers?countryCode=CN');
  });

  it('measures how many items say who supplies them and who makes them: a ring each, the share in its middle and the measure in words', async () => {
    const { card } = await open();
    const coverage = card('Sourcing coverage') as HTMLElement;
    const meters = [...coverage.querySelectorAll<HTMLElement>('erp-meter')];

    expect(meters.map((meter) => meter.getAttribute('data-shape'))).toEqual(['ring', 'ring']);
    expect(meters.map((meter) => textOf(meter.querySelector('.emphasis')!))).toEqual(['89%', '87%']);
    expect(meters.map((meter) => textOf(meter.querySelector('.head')!))).toEqual(['Items that name a supplier 1,184 of 1,331', 'Items that name a manufacturer 1,163 of 1,331']);
    expect(meters.map((meter) => meter.querySelector('[role="meter"]')?.getAttribute('aria-valuetext'))).toEqual(['1,184 of 1,331', '1,163 of 1,331']);
    // Two rings side by side are told apart by their hue as well as by their words.
    expect(meters.map((meter) => meter.getAttribute('data-tone'))).toEqual(['primary', 'accent']);
  });

  it('draws how the lists filled up over the last days: a band for each list, the suppliers at the bottom, and a table of every figure', async () => {
    const { card } = await open();
    const graph = card('Records over the last 4 days') as HTMLElement;

    expect([...graph.querySelectorAll('.key')].map((key) => textOf(key))).toEqual(['Suppliers 8,063', 'Items 1,331', 'Customers 84']);
    expect([...graph.querySelectorAll('.mark')].map((mark) => textOf(mark))).toEqual(['14 Dec', '15 Dec', '17 Dec']);
    expect([...graph.querySelectorAll('tbody tr')].map((row) => [...row.children].map((cell) => textOf(cell)).join(' | '))[0]).toBe('14 Dec | 922 | 9 | 84');
    expect(textOf(graph.querySelector('caption')!)).toBe('Records over the last 4 days');
  });

  it('gives each list one hue, the same on its tile and in the graph, in the order in which neighbours can be told apart', async () => {
    const { element, card } = await open();
    const wells = [...element.querySelectorAll('.tiles .glyph')].map((glyph) => glyph.getAttribute('data-tone'));
    const bands = [...card('Records over the last 4 days')!.querySelectorAll('.key .swatch')].map((swatch) => swatch.getAttribute('data-tone'));

    // The tiles are RFQs, Customers, Suppliers, Items; the bands are Suppliers, Items, Customers.
    expect(wells).toEqual(['primary', 'secondary', 'primary', 'accent']);
    expect(bands).toEqual(['primary', 'accent', 'secondary']);
    // The work in hand shares the brand's hue with the suppliers, and is told from them by its filled well.
    expect([...element.querySelectorAll('.tiles .glyph')].map((glyph) => glyph.hasAttribute('data-filled'))).toEqual([true, false, false, false]);
  });

  it('never stacks the third hue on the first: a person who sees two of the lists gets the first two hues', async () => {
    summary.mockReturnValue(of({ ...SUMMARY, items: null, growth: { days: SUMMARY.growth!.days.map((day) => ({ ...day, items: null })) } }));
    const { element, card } = await open();

    expect([...card('Records over the last 4 days')!.querySelectorAll('.key')].map((key) => `${key.querySelector('.swatch')?.getAttribute('data-tone')} ${textOf(key)}`)).toEqual([
      'primary Suppliers 8,063',
      'accent Customers 84',
    ]);
    expect([...element.querySelectorAll('.tiles .glyph')].map((glyph) => glyph.getAttribute('data-tone'))).toEqual(['primary', 'accent', 'primary']);
  });

  it('shows what kinds of supplier there are as a ring: each category a link to its suppliers, and those of no category as what is left empty', async () => {
    const { card, links } = await open();
    const ring = card('Suppliers by category') as HTMLElement;

    expect(textOf(ring.querySelector('.centre')!)).toBe('8,063 suppliers');
    expect([...ring.querySelectorAll('.legend .row')].map((row) => textOf(row))).toEqual(['Manufacturer 5,681 suppliers 70%', 'No category 2,382 suppliers 30%']);
    expect([...ring.querySelectorAll('.arc')].map((arc) => arc.getAttribute('data-tone'))).toEqual(['primary', 'muted']);
    expect(links('erp-donut-chart a')).toEqual(['/operations/suppliers?supplierCategoryId=9']);
  });

  it('names at most the categories whose hues can sit side by side, and puts the rest together', async () => {
    const byCategory = [
      { id: 1, name: 'Manufacturer', count: 50 },
      { id: 2, name: 'Stockist', count: 30 },
      { id: 3, name: 'Distributer', count: 15 },
      { id: 4, name: 'Exclusive', count: 5 },
    ];
    summary.mockReturnValue(of({ ...SUMMARY, suppliers: { ...SUMMARY.suppliers!, total: 100, withoutCategory: 0, byCategory } }));
    const first = await open();
    expect([...first.card('Suppliers by category')!.querySelectorAll('.legend .row')].map((row) => `${row.querySelector('.swatch')?.getAttribute('data-tone')} ${textOf(row)}`)).toEqual([
      'primary Manufacturer 50 suppliers 50%',
      'accent Stockist 30 suppliers 30%',
      'secondary Distributer 15 suppliers 15%',
      'neutral Other categories 5 suppliers 5%',
    ]);

    // Three categories and nothing after them: the third would sit beside the first where the ring closes, so it is not given the third hue.
    TestBed.resetTestingModule();
    configure();
    summary.mockReturnValue(of({ ...SUMMARY, suppliers: { ...SUMMARY.suppliers!, total: 95, withoutCategory: 0, byCategory: byCategory.slice(0, 3) } }));
    const second = await open();
    expect([...second.card('Suppliers by category')!.querySelectorAll('.legend .row')].map((row) => `${row.querySelector('.swatch')?.getAttribute('data-tone')} ${textOf(row)}`)).toEqual([
      'primary Manufacturer 50 suppliers 53%',
      'accent Stockist 30 suppliers 32%',
      'neutral Other categories 15 suppliers 16%',
    ]);
  });

  it('names no supplier anywhere: suppliers are counted', async () => {
    const { element } = await open();

    expect(element.querySelectorAll('[href*="/operations/suppliers?view"]').length).toBe(0);
  });

  it('draws only the parts the server answered with', async () => {
    summary.mockReturnValue(of({ ...NOTHING, customers: { total: 3, active: 3 } }));
    const { element, tiles, card } = await open();

    expect(tiles()).toEqual(['Customers 3 All active']);
    expect(card('RFQs')).toBeUndefined();
    expect(card('Items by main group')).toBeUndefined();
    expect(card('Suppliers by country')).toBeUndefined();
    expect(card('Sourcing coverage')).toBeUndefined();
    expect(card('Suppliers by category')).toBeUndefined();
    expect(element.querySelectorAll('erp-card').length).toBe(0);
  });

  it('tells a person who may open no list that there is nothing to show yet, and offers nothing to press', async () => {
    allowed.set([]);
    summary.mockReturnValue(of(NOTHING));
    const { element } = await open();

    expect(textOf(element)).toContain('Nothing to show yet');
    expect(element.querySelector('.tiles')).toBeNull();
    expect(element.querySelector('button')).toBeNull();
  });

  it('puts the figures in places that are already there while they are on their way', async () => {
    allowed.set(['operations.basic.customers.customer.view', 'procurement.basic.items.item.view']);
    summary.mockReturnValue(NEVER);
    const fixture = TestBed.createComponent(DashboardPage);
    fixture.detectChanges();
    const element = fixture.nativeElement as HTMLElement;

    expect([...element.querySelectorAll('.tiles erp-stat-tile .label')].map((label) => textOf(label))).toEqual(['Customers', 'Items']);
    expect(element.querySelectorAll('.tiles erp-skeleton').length).toBe(2);
    expect(element.querySelector('.tiles')?.getAttribute('aria-busy')).toBe('true');
    expect(textOf(element)).toContain('Loading the figures');
    await expectNoAxeViolations(element);
  });

  it('asks for a company first when none is chosen, and asks the server nothing', async () => {
    selection.set({ companyId: null, branchId: null, yearId: null, periodId: null });
    const { element } = await open();

    expect(summary).not.toHaveBeenCalled();
    expect(textOf(element)).toContain('Choose a company first');
    buttonByName(element, 'Choose a company').click();
    expect(requestSelection).toHaveBeenCalled();
  });

  it('tells a person who was given no company that there is nothing to show yet, and offers nothing to press', async () => {
    selection.set({ companyId: null, branchId: null, yearId: null, periodId: null });
    load.set('empty');
    const { element } = await open();

    expect(summary).not.toHaveBeenCalled();
    expect(textOf(element)).toContain('Nothing to show yet');
    expect(textOf(element)).toContain('When you are given a company to work in, its figures appear here.');
    expect(element.querySelector('button')).toBeNull();
  });

  it('waits, and asks nobody to choose, while where the person works is still being found out', async () => {
    selection.set({ companyId: null, branchId: null, yearId: null, periodId: null });
    load.set('loading');
    const { element } = await open();

    expect(summary).not.toHaveBeenCalled();
    expect(textOf(element)).not.toContain('Choose a company');
    expect(textOf(element.querySelector('[aria-busy="true"]') as Element)).toBe('Loading the dashboard');
    await expectNoAxeViolations(element);
  });

  it('reads the figures again when the person works somewhere else', async () => {
    const { fixture } = await open();
    expect(summary).toHaveBeenCalledTimes(1);

    selection.set({ companyId: 1, branchId: 6, yearId: null, periodId: null });
    fixture.detectChanges();
    await fixture.whenStable();

    expect(summary).toHaveBeenCalledTimes(2);
  });

  it('reads them again when asked to', async () => {
    const { fixture, element } = await open();

    buttonByName(element, 'Refresh').click();
    fixture.detectChanges();
    await fixture.whenStable();

    expect(summary).toHaveBeenCalledTimes(2);
  });

  it('says why the figures could not be loaded, and tries again', async () => {
    summary.mockReturnValue(throwError(() => new ApiError(503, 'unavailable', 'The service is not answering.')));
    const { fixture, element } = await open();

    expect(textOf(element)).toContain('The figures could not be loaded');
    expect(textOf(element)).toContain('The service is not answering.');

    summary.mockReturnValue(of(SUMMARY));
    buttonByName(element, 'Try again').click();
    fixture.detectChanges();
    await fixture.whenStable();
    fixture.detectChanges();

    expect(textOf(element)).not.toContain('could not be loaded');
    expect(textOf(element)).toContain('Sourcing coverage');
  });

  it.each([
    ['with everything', SUMMARY],
    ['with no RFQs yet', { ...SUMMARY, rfqs: { draft: 0, submitted: 0, returned: 0, approved: 0, sent: 0, awaitingMyApproval: 0, latest: [] } }],
    ['with nothing to show', NOTHING],
    ['for a person who may open no list', NOTHING],
  ])('has no accessibility violations %s', async (_name, figures) => {
    summary.mockReturnValue(of(figures));
    const { element } = await open();

    await expectNoAxeViolations(element);
  });
});
