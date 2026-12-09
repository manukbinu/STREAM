import { signal } from '@angular/core';
import { TestBed } from '@angular/core/testing';
import { ApiError, WorkingContextStore, type ContextOption, type ContextView, type PeriodOption } from '@erp/core';
import { ModalService } from '@erp/ui';
import { lastValueFrom } from 'rxjs';
import { afterEach, beforeEach, vi } from 'vitest';
import { expectNoAxeViolations } from '../../../testing/axe';
import { buttonByName, textOf } from '../../../testing/dom';
import { ContextSelectionDialog, type ContextSelectionResult } from './context-selection-dialog';

const NORTHWIND: ContextOption = { id: 1, label: 'Northwind Traders', description: 'NWT' };
const CONTOSO: ContextOption = { id: 2, label: 'Contoso Ltd', description: 'CON' };
const HEAD_OFFICE: ContextOption = { id: 11, label: 'Head office', description: 'HQ' };
const LAGOS: ContextOption = { id: 12, label: 'Lagos', description: 'LOS' };
const FY2025: ContextOption = { id: 40, label: '2025', description: 'FY2025' };
const FY2026: ContextOption = { id: 41, label: '2026', description: 'FY2026' };
const FY2027: ContextOption = { id: 42, label: '2027', description: 'FY2027 · no period to work in yet', disabled: true };
const DEC25: PeriodOption = { id: 50, label: 'December 2025', description: 'Closed · 2025-12', status: 'closed', yearId: 40 };
const MAR26: PeriodOption = { id: 53, label: 'March 2026', description: 'Open · 2026-03', status: 'open', yearId: 41 };
const JUN26: PeriodOption = { id: 56, label: 'June 2026', description: 'Open · 2026-06', status: 'open', yearId: 41 };
const JAN27: PeriodOption = { id: 63, label: 'January 2027', description: 'Draft · 2027-01', status: 'draft', yearId: 42, disabled: true };
const PROPOSALS = { 40: 50, 41: 56 };

/** What the store answers for a company's lists: its branches, and (when it has them) its years and periods. */
const lists = (branches: readonly ContextOption[], more: Record<string, unknown> = {}) => ({
  ok: true,
  branches,
  years: [],
  periods: [],
  proposals: {},
  proposedPeriodId: null,
  ...more,
});

describe('ContextSelectionDialog', () => {
  const view = signal<ContextView>({ load: 'ready', companies: [], branches: [], years: [], periods: [], selection: { companyId: null, branchId: null, yearId: null, periodId: null } });
  const optionsFor = vi.fn<(companyId: number) => Promise<unknown>>();
  const apply = vi.fn<(choice: { companyId: number; branchId: number | null; financialPeriodId?: number | null }) => Promise<unknown>>();

  beforeEach(() => {
    optionsFor.mockReset();
    apply.mockReset().mockResolvedValue({ ok: true });
    view.set({
      load: 'ready',
      companies: [NORTHWIND, CONTOSO],
      branches: [],
      years: [],
      periods: [],
      selection: { companyId: null, branchId: null, yearId: null, periodId: null },
    });
    TestBed.configureTestingModule({
      providers: [
        {
          provide: WorkingContextStore,
          useValue: { view, selection: () => view().selection, optionsFor, apply },
        },
      ],
    });
  });

  afterEach(() => {
    TestBed.inject(ModalService).closeAll();
  });

  const body = () => document.body;
  const selects = () => [...document.querySelectorAll<HTMLButtonElement>('[role="dialog"] button[role="combobox"]')];
  const field = (name: string) => selects().find((select) => (select.closest('erp-select') as HTMLElement).textContent?.includes(name)) as HTMLButtonElement;

  async function open() {
    const ref = TestBed.inject(ModalService).open<ContextSelectionDialog, ContextSelectionResult>(ContextSelectionDialog, {
      title: 'Where are you working?',
      mode: 'edit',
      size: 'sm',
    });
    await vi.waitFor(() => expect(selects().length).toBeGreaterThan(0));
    return ref;
  }

  async function choose(select: HTMLButtonElement, option: string) {
    select.click();
    await vi.waitFor(() => expect(document.querySelectorAll('.cdk-overlay-container [role="option"]').length).toBeGreaterThan(0));
    const found = [...document.querySelectorAll<HTMLElement>('.cdk-overlay-container [role="option"]')].find((candidate) => textOf(candidate).includes(option));
    (found as HTMLElement).click();
  }

  const continueButton = () => buttonByName(body(), 'Continue');

  it('asks for a company, and for nothing else until there is one', async () => {
    await open();

    expect(textOf(body())).toContain('Choose the company and branch you are working in');
    expect(selects()).toHaveLength(2);
    expect(field('Branch').disabled).toBe(true);
    expect(continueButton().disabled).toBe(true);
  });

  it('starts from what the person has already chosen', async () => {
    view.update((current) => ({ ...current, branches: [HEAD_OFFICE, LAGOS], selection: { ...current.selection, companyId: 1, branchId: 12 } }));
    await open();

    expect(textOf(field('Company'))).toContain('Northwind Traders');
    expect(textOf(field('Branch'))).toContain('Lagos');
    expect(continueButton().disabled).toBe(false);
  });

  it('offers the branches of the company that was chosen, and asks for one when there are several', async () => {
    optionsFor.mockResolvedValue(lists([HEAD_OFFICE, LAGOS]));
    await open();

    await choose(field('Company'), 'Northwind Traders');
    await vi.waitFor(() => expect(optionsFor).toHaveBeenCalledWith(1));
    await vi.waitFor(() => expect(field('Branch').disabled).toBe(false));

    expect(continueButton().disabled).toBe(true);
    await choose(field('Branch'), 'Lagos');
    await vi.waitFor(() => expect(continueButton().disabled).toBe(false));
  });

  it('takes the only branch there is, because that is not a choice', async () => {
    optionsFor.mockResolvedValue(lists([HEAD_OFFICE]));
    await open();

    await choose(field('Company'), 'Contoso Ltd');

    await vi.waitFor(() => expect(textOf(field('Branch'))).toContain('Head office'));
    expect(continueButton().disabled).toBe(false);
  });

  it('is complete with a company that has no branch the person may use', async () => {
    optionsFor.mockResolvedValue(lists([]));
    await open();

    await choose(field('Company'), 'Contoso Ltd');

    await vi.waitFor(() => expect(optionsFor).toHaveBeenCalled());
    await vi.waitFor(() => expect(continueButton().disabled).toBe(false));
  });

  it('applies the choice once, and closes saying it changed something', async () => {
    optionsFor.mockResolvedValue(lists([HEAD_OFFICE, LAGOS]));
    const ref = await open();
    await choose(field('Company'), 'Northwind Traders');
    await vi.waitFor(() => expect(field('Branch').disabled).toBe(false));
    await choose(field('Branch'), 'Head office');
    await vi.waitFor(() => expect(continueButton().disabled).toBe(false));

    continueButton().click();

    expect(await lastValueFrom(ref.closed)).toBe(true);
    expect(apply).toHaveBeenCalledExactlyOnceWith({ companyId: 1, branchId: 11 });
  });

  it('says why, and stays open, when the server does not accept the choice', async () => {
    optionsFor.mockResolvedValue(lists([]));
    apply.mockResolvedValue({ ok: false, error: new ApiError(403, 'context.company_not_authorized', 'You cannot work in that company.') });
    await open();
    await choose(field('Company'), 'Contoso Ltd');
    await vi.waitFor(() => expect(continueButton().disabled).toBe(false));

    continueButton().click();

    await vi.waitFor(() => expect(textOf(body())).toContain('You cannot work in that company.'));
    expect(document.querySelector('[role="dialog"]')).not.toBeNull();
    expect(continueButton().disabled).toBe(false);
  });

  it('says why when the branches of a company cannot be had', async () => {
    optionsFor.mockResolvedValue({ ok: false, error: new ApiError(403, 'context.company_not_authorized', 'You cannot work in that company.') });
    await open();

    await choose(field('Company'), 'Contoso Ltd');

    await vi.waitFor(() => expect(textOf(body())).toContain('You cannot work in that company.'));
    expect(continueButton().disabled).toBe(true);
  });

  describe('the financial year and period', () => {
    /** A company with two years behind it and this one under way, the person working in June. */
    function inJune(missing: ContextView['missing'] = []) {
      view.update((current) => ({
        ...current,
        branches: [HEAD_OFFICE, LAGOS],
        years: [FY2025, FY2026, FY2027],
        periods: [DEC25, MAR26, JUN26, JAN27],
        proposals: PROPOSALS,
        selection: { companyId: 1, branchId: 11, yearId: 41, periodId: 56 },
        missing,
      }));
    }

    it('says nothing of them, and has no selects for them, while the company has no year', async () => {
      await open();

      expect(textOf(body())).toContain('Choose the company and branch you are working in');
      expect(selects().map((select) => (select.closest('erp-select') as HTMLElement).textContent?.trim().split('\n')[0])).toHaveLength(2);
    });

    it('asks for them when the company has a year, starting from where the person is', async () => {
      inJune();
      await open();

      expect(textOf(body())).toContain('Choose the company, branch and financial period you are working in');
      expect(selects()).toHaveLength(4);
      expect(textOf(field('Financial year'))).toContain('2026');
      expect(textOf(field('Financial period'))).toContain('June 2026');
      expect(continueButton().disabled).toBe(false);
    });

    it('offers the periods of the year that is chosen, a Draft one not to be chosen', async () => {
      inJune();
      await open();

      field('Financial period').click();
      await vi.waitFor(() => expect(document.querySelectorAll('.cdk-overlay-container [role="option"]').length).toBeGreaterThan(0));

      expect([...document.querySelectorAll('.cdk-overlay-container [role="option"]')].map((option) => textOf(option as HTMLElement))).toEqual([
        expect.stringContaining('March 2026'),
        expect.stringContaining('June 2026'),
      ]);
    });

    it('does not offer a year that has nothing to work in', async () => {
      inJune();
      await open();

      field('Financial year').click();
      await vi.waitFor(() => expect(document.querySelectorAll('.cdk-overlay-container [role="option"]').length).toBeGreaterThan(0));

      const options = [...document.querySelectorAll<HTMLElement>('.cdk-overlay-container [role="option"]')];
      expect(options.map((option) => [textOf(option), option.getAttribute('aria-disabled')])).toEqual([
        [expect.stringContaining('2025'), null],
        [expect.stringContaining('2026'), null],
        [expect.stringContaining('2027'), 'true'],
      ]);
    });

    it('proposes a period of a year that is chosen, and the person can choose another', async () => {
      inJune();
      await open();

      await choose(field('Financial year'), '2025');
      await vi.waitFor(() => expect(textOf(field('Financial period'))).toContain('December 2025'));
      await choose(field('Financial period'), 'December 2025');
      expect(textOf(field('Financial year'))).toContain('2025');

      await choose(field('Financial year'), '2026');
      await vi.waitFor(() => expect(textOf(field('Financial period'))).toContain('June 2026'));
    });

    it('keeps the year of a period that is chosen, and says it when the year was not', async () => {
      inJune();
      await open();
      await choose(field('Financial year'), '2025');
      await vi.waitFor(() => expect(textOf(field('Financial period'))).toContain('December 2025'));

      // Back to 2026, which proposes June, and then to March by choosing the period itself.
      await choose(field('Financial year'), '2026');
      await vi.waitFor(() => expect(textOf(field('Financial period'))).toContain('June 2026'));
      await choose(field('Financial period'), 'March 2026');
      await vi.waitFor(() => expect(textOf(field('Financial period'))).toContain('March 2026'));

      expect(textOf(field('Financial year'))).toContain('2026');
      expect(textOf(field('Financial period'))).toContain('March 2026');
    });

    it('says the year of a period that is chosen before any year is', async () => {
      inJune(['period']);
      view.update((current) => ({ ...current, selection: { companyId: 1, branchId: 11, yearId: null, periodId: null } }));
      await open();

      await choose(field('Financial period'), 'December 2025');

      await vi.waitFor(() => expect(textOf(field('Financial year'))).toContain('2025'));
      expect(continueButton().disabled).toBe(false);
    });

    it('asks for the period when it is the only thing missing, and cannot go on without it', async () => {
      inJune(['period']);
      view.update((current) => ({ ...current, selection: { companyId: 1, branchId: 11, yearId: null, periodId: null } }));
      await open();

      expect(continueButton().disabled).toBe(true);

      await choose(field('Financial year'), '2026');
      await vi.waitFor(() => expect(textOf(field('Financial period'))).toContain('June 2026'));

      expect(continueButton().disabled).toBe(false);
    });

    it('sends the period with the company and the branch', async () => {
      inJune();
      const ref = await open();
      await choose(field('Financial period'), 'March 2026');

      continueButton().click();

      expect(await lastValueFrom(ref.closed)).toBe(true);
      expect(apply).toHaveBeenCalledExactlyOnceWith({ companyId: 1, branchId: 11, financialPeriodId: 53 });
    });

    it('starts a company that is chosen here from the period nearest to today, and offers its years', async () => {
      optionsFor.mockResolvedValue(lists([HEAD_OFFICE], { years: [FY2025, FY2026], periods: [DEC25, MAR26, JUN26], proposals: PROPOSALS, proposedPeriodId: 56 }));
      const ref = await open();

      await choose(field('Company'), 'Contoso Ltd');

      await vi.waitFor(() => expect(textOf(field('Financial period'))).toContain('June 2026'));
      expect(textOf(field('Financial year'))).toContain('2026');
      expect(textOf(body())).toContain('financial period you are working in');
      expect(continueButton().disabled).toBe(false);

      continueButton().click();
      expect(await lastValueFrom(ref.closed)).toBe(true);
      expect(apply).toHaveBeenCalledExactlyOnceWith({ companyId: 2, branchId: 11, financialPeriodId: 56 });
    });

    it('starts over for a company that is chosen here, so that the years of the last one are not carried over', async () => {
      inJune();
      optionsFor.mockResolvedValue(lists([HEAD_OFFICE]));
      await open();

      await choose(field('Company'), 'Contoso Ltd');

      await vi.waitFor(() => expect(selects()).toHaveLength(2));
      expect(textOf(body())).toContain('Choose the company and branch you are working in');
    });

    it('does not insist on a period for a company whose periods have all yet to be opened', async () => {
      optionsFor.mockResolvedValue(lists([HEAD_OFFICE], { years: [FY2027], periods: [JAN27], proposals: {}, proposedPeriodId: null }));
      await open();

      await choose(field('Company'), 'Contoso Ltd');

      await vi.waitFor(() => expect(selects()).toHaveLength(4));
      expect(continueButton().disabled).toBe(false);
    });

    it('has nothing an accessibility check can fault', async () => {
      inJune();
      await open();

      await expectNoAxeViolations(document.querySelector('[role="dialog"]') as HTMLElement);
    });
  });

  it('can be left, and then changes nothing', async () => {
    const ref = await open();

    buttonByName(body(), 'Not now').click();

    expect(await lastValueFrom(ref.closed, { defaultValue: undefined })).toBeUndefined();
    expect(apply).not.toHaveBeenCalled();
  });

  it('has nothing an accessibility check can fault', async () => {
    view.update((current) => ({ ...current, branches: [HEAD_OFFICE, LAGOS], selection: { ...current.selection, companyId: 1, branchId: 11 } }));
    await open();

    await expectNoAxeViolations(document.querySelector('[role="dialog"]') as HTMLElement);
  });
});
