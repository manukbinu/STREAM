import { signal } from '@angular/core';
import { TestBed } from '@angular/core/testing';
import { ApiError, WorkingContextStore, type ContextOption, type ContextView } from '@erp/core';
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

describe('ContextSelectionDialog', () => {
  const view = signal<ContextView>({ load: 'ready', companies: [], branches: [], years: [], periods: [], selection: { companyId: null, branchId: null, yearId: null, periodId: null } });
  const optionsFor = vi.fn<(companyId: number) => Promise<unknown>>();
  const apply = vi.fn<(choice: { companyId: number; branchId: number | null }) => Promise<unknown>>();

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
    optionsFor.mockResolvedValue({ ok: true, branches: [HEAD_OFFICE, LAGOS] });
    await open();

    await choose(field('Company'), 'Northwind Traders');
    await vi.waitFor(() => expect(optionsFor).toHaveBeenCalledWith(1));
    await vi.waitFor(() => expect(field('Branch').disabled).toBe(false));

    expect(continueButton().disabled).toBe(true);
    await choose(field('Branch'), 'Lagos');
    await vi.waitFor(() => expect(continueButton().disabled).toBe(false));
  });

  it('takes the only branch there is, because that is not a choice', async () => {
    optionsFor.mockResolvedValue({ ok: true, branches: [HEAD_OFFICE] });
    await open();

    await choose(field('Company'), 'Contoso Ltd');

    await vi.waitFor(() => expect(textOf(field('Branch'))).toContain('Head office'));
    expect(continueButton().disabled).toBe(false);
  });

  it('is complete with a company that has no branch the person may use', async () => {
    optionsFor.mockResolvedValue({ ok: true, branches: [] });
    await open();

    await choose(field('Company'), 'Contoso Ltd');

    await vi.waitFor(() => expect(optionsFor).toHaveBeenCalled());
    await vi.waitFor(() => expect(continueButton().disabled).toBe(false));
  });

  it('applies the choice once, and closes saying it changed something', async () => {
    optionsFor.mockResolvedValue({ ok: true, branches: [HEAD_OFFICE, LAGOS] });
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
    optionsFor.mockResolvedValue({ ok: true, branches: [] });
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
