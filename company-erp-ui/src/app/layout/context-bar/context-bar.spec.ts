import { TestBed } from '@angular/core/testing';
import { provideRouter } from '@angular/router';
import { EMPTY_CONTEXT, type ContextView, type PeriodOption } from '@erp/core';
import { PERMISSION_CHECKER } from '@erp/ui/tokens';
import { beforeEach, vi } from 'vitest';
import { expectNoAxeViolations } from '../../../testing/axe';
import { buttonByName, textOf } from '../../../testing/dom';
import { ContextBar } from './context-bar';

const PERIODS: PeriodOption[] = [
  { id: 31, label: 'January 2026', status: 'locked' },
  { id: 32, label: 'February 2026', status: 'closed' },
  { id: 33, label: 'March 2026', status: 'open' },
  { id: 34, label: 'April 2026', status: 'draft', disabled: true },
];

const READY: ContextView = {
  load: 'ready',
  companies: [
    { id: 1, label: 'Northwind Traders' },
    { id: 2, label: 'Contoso Ltd' },
  ],
  branches: [
    { id: 11, label: 'Head office' },
    { id: 12, label: 'Lagos' },
  ],
  years: [{ id: 21, label: 'FY 2026' }],
  periods: PERIODS,
  selection: { companyId: 1, branchId: 11, yearId: 21, periodId: 33 },
};

describe('ContextBar', () => {
  beforeEach(() => TestBed.configureTestingModule({ providers: [provideRouter([])] }));

  async function render(view: ContextView) {
    const fixture = TestBed.createComponent(ContextBar);
    fixture.componentRef.setInput('view', view);
    fixture.detectChanges();
    // `ngModel` writes each select's value on the next microtask.
    await fixture.whenStable();
    fixture.detectChanges();
    const element = fixture.nativeElement as HTMLElement;
    const selects = () => [...element.querySelectorAll<HTMLButtonElement>('button[role="combobox"]')];
    const select = (name: RegExp) => selects().find((candidate) => name.test(candidate.getAttribute('aria-label') ?? candidate.textContent ?? '')) as HTMLButtonElement;
    return { fixture, element, selects, select, emitted: { selected: vi.fn(), retried: vi.fn() } };
  }

  describe('loading', () => {
    it('says it is busy, offers nothing to choose, and tells a screen reader what is happening', async () => {
      const { element, selects } = await render({ ...READY, load: 'loading' });

      expect(element.querySelector('[aria-busy="true"]')).not.toBeNull();
      expect(textOf(element)).toContain('Loading the working context');
      expect(selects()).toEqual([]);
      await expectNoAxeViolations(element);
    });
  });

  describe('when the lists could not be loaded', () => {
    it('says what went wrong, as an alert, and offers another try', async () => {
      const { fixture, element } = await render({ ...EMPTY_CONTEXT, load: 'error', message: 'The server did not answer.' });
      const retried = vi.fn();
      fixture.componentInstance.retried.subscribe(retried);

      expect(element.querySelector('[role="alert"]')?.textContent).toContain('The server did not answer.');
      buttonByName(element, 'Try again').click();

      expect(retried).toHaveBeenCalledOnce();
      await expectNoAxeViolations(element);
    });

    it('has words of its own when the server gave none', async () => {
      const { element } = await render({ ...EMPTY_CONTEXT, load: 'error' });

      expect(textOf(element)).toContain('The working context could not be loaded.');
    });
  });

  describe('with no company yet', () => {
    it('says so, and has nothing to choose from', async () => {
      const { element, selects } = await render(EMPTY_CONTEXT);

      expect(element.querySelector('[role="status"]')?.textContent).toContain('No company yet');
      expect(selects()).toEqual([]);
      await expectNoAxeViolations(element);
    });

    it('offers a way to add one to a person who may', async () => {
      const { element } = await render(EMPTY_CONTEXT);

      const link = element.querySelector<HTMLAnchorElement>('a.note-link');
      expect(link?.textContent).toContain('Add a company');
      expect(link?.getAttribute('href')).toBe('/administration/companies');
    });

    it('does not, to a person who may not', async () => {
      TestBed.overrideProvider(PERMISSION_CHECKER, { useValue: { can: () => false } });
      const { element } = await render(EMPTY_CONTEXT);

      expect(element.querySelector('a.note-link')).toBeNull();
    });
  });

  describe('ready', () => {
    it('has a select for the company, the branch, the financial year and the financial period, showing what is chosen', async () => {
      const { element, selects } = await render(READY);

      expect(selects().map((select) => select.getAttribute('aria-label'))).toEqual([
        expect.stringContaining('Company'),
        expect.stringContaining('Branch'),
        expect.stringContaining('Financial year'),
        expect.stringContaining('Financial period'),
      ]);
      expect(textOf(element)).toContain('Northwind Traders');
      expect(textOf(element)).toContain('Head office');
      expect(textOf(element)).toContain('FY 2026');
      expect(textOf(element)).toContain('March 2026');
      await expectNoAxeViolations(element);
    });

    it('says the period is open, and that a closed or a locked one is not', async () => {
      const open = await render(READY);
      expect(textOf(open.element)).toContain('Open');

      for (const [periodId, word] of [[32, 'Closed'], [31, 'Locked']] as const) {
        const { element } = await render({ ...READY, selection: { ...READY.selection, periodId } });
        expect(textOf(element)).toContain(word);
        expect(textOf(element)).toContain('new transactions cannot be posted');
      }
    });

    it('says nothing about a draft period, which cannot be chosen anyway', async () => {
      const { element } = await render({ ...READY, selection: { ...READY.selection, periodId: 34 } });

      expect(element.querySelector('erp-status-badge')).toBeNull();
    });

    it('makes a level with one choice read-only, and a level with none unavailable, and says why', async () => {
      const { select, element } = await render({
        ...READY,
        companies: [READY.companies[0]],
        branches: [],
        years: [],
        periods: [],
        selection: { companyId: 1, branchId: null, yearId: null, periodId: null },
      });

      expect(select(/Company/).getAttribute('aria-readonly')).toBe('true');
      expect(select(/Branch/).disabled).toBe(true);
      expect(select(/Financial year/).disabled).toBe(true);
      expect(select(/Financial period/).disabled).toBe(true);
      expect(textOf(element)).toContain('No branch');
      expect(textOf(element)).toContain('No financial year');
      expect(textOf(element)).toContain('No period');
    });

    it('says there is no open period when every period is closed or locked and none is chosen', async () => {
      const { element } = await render({
        ...READY,
        periods: PERIODS.filter((period) => period.status === 'closed' || period.status === 'locked'),
        selection: { ...READY.selection, periodId: null },
      });

      expect(textOf(element)).toContain('No open period');
    });

    it('says what the person chose, and where', async () => {
      const { fixture, select } = await render(READY);
      const selected = vi.fn();
      fixture.componentInstance.selected.subscribe(selected);

      select(/Company/).click();
      fixture.detectChanges();
      const option = [...document.querySelectorAll<HTMLElement>('[role="option"]')].find((candidate) => candidate.textContent?.includes('Contoso Ltd')) as HTMLElement;
      option.click();

      expect(selected).toHaveBeenCalledWith({ level: 'company', id: 2 });
    });
  });
  describe('when a choice does not stand', () => {
    it('shows what the person chose until the store says otherwise, and then puts the old choice back', async () => {
      const { fixture, select } = await render(READY);

      select(/Company/).click();
      fixture.detectChanges();
      const option = [...document.querySelectorAll<HTMLElement>('[role="option"]')].find((candidate) => candidate.textContent?.includes('Contoso Ltd')) as HTMLElement;
      option.click();
      fixture.detectChanges();
      await fixture.whenStable();
      fixture.detectChanges();
      expect(textOf(select(/Company/))).toContain('Contoso Ltd');

      // The store says the same as before: a new view with the old selection, as it does when a choice is refused or fails.
      fixture.componentRef.setInput('view', { ...READY, selection: { ...READY.selection } });
      fixture.detectChanges();
      await fixture.whenStable();
      fixture.detectChanges();

      expect(textOf(select(/Company/))).toContain('Northwind Traders');
    });
  });

  describe('on a phone', () => {
    it('has one button that says where the person works and opens the dialog that asks', async () => {
      const { fixture, element } = await render(READY);
      const opened = vi.fn();
      fixture.componentInstance.opened.subscribe(opened);

      const summary = element.querySelector<HTMLElement>('.summary');
      expect(textOf(summary as HTMLElement)).toContain('Northwind Traders · Head office');
      summary?.querySelector('button')?.click();

      expect(opened).toHaveBeenCalledTimes(1);
    });

    it('says the person has to choose, when nothing is chosen', async () => {
      const { element } = await render({ ...READY, selection: { companyId: null, branchId: null, yearId: null, periodId: null }, missing: ['company'] });

      const summary = element.querySelector<HTMLElement>('.summary');
      expect(textOf(summary as HTMLElement)).toContain('Choose where you work');
      expect(summary?.hasAttribute('data-attention')).toBe(true);
    });

    it('names the company alone while no branch is chosen', async () => {
      const { element } = await render({ ...READY, selection: { companyId: 1, branchId: null, yearId: null, periodId: null }, missing: ['branch'] });

      expect(textOf(element.querySelector('.summary') as HTMLElement)).toContain('Northwind Traders');
      expect(textOf(element.querySelector('.summary') as HTMLElement)).not.toContain('·');
    });
  });

  describe('when the branch is still to be chosen', () => {
    it('asks for it in the select, in words', async () => {
      const { select } = await render({ ...READY, selection: { companyId: 1, branchId: null, yearId: null, periodId: null }, missing: ['branch'] });

      expect(select(/branch/i).textContent).toContain('Choose a branch');
    });
  });

});
