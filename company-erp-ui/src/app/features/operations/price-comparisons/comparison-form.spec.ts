import { TestBed } from '@angular/core/testing';
import { provideRouter } from '@angular/router';
import { ApiError } from '@erp/core';
import { ConfirmService, ModalService, NotificationService, PERMISSION_CHECKER, type RecordModalData } from '@erp/ui';
import { Subject, of, throwError } from 'rxjs';
import { afterEach, beforeEach, vi } from 'vitest';
import { expectNoAxeViolations } from '../../../../testing/axe';
import {
  SUPPLIES,
  bolt,
  comparisonDetail,
  comparisonFigures,
  comparisonNote,
  comparisonRate,
  completedComparison,
  figuresWithoutCurrency,
  gasket,
  valve,
} from '../../../../testing/comparison';
import { costChain } from '../../../../testing/cost-sheet';
import { buttonByName, fieldByLabel, textOf, typeInto, wordsOf } from '../../../../testing/dom';
import { exporterStub, hasExportMenu } from '../../../../testing/export';
import { wordsUnder } from '../../../../testing/item-lines';
import { CostSheetOpener } from '../cost-sheets/cost-sheet-opener';
import { OPERATIONS_PERMISSIONS } from '../permissions';
import { RfqsApi } from '../rfqs/rfqs-api';
import { ComparisonForm } from './comparison-form';
import type { ComparisonDetail, ComparisonFigures } from './comparison-models';
import { ComparisonsApi } from './comparisons-api';

const MENU = 'Print or export this price comparison';
const refusal = (status: number, code: string, message: string, errors: Record<string, string[]> = {}) => throwError(() => new ApiError(status, code, message, errors));

describe('ComparisonForm', () => {
  const api = {
    address: () => '/api/v1/operations/price-comparisons',
    get: vi.fn<ComparisonsApi['get']>(),
    preview: vi.fn<ComparisonsApi['preview']>(),
    update: vi.fn<ComparisonsApi['update']>(),
    complete: vi.fn<ComparisonsApi['complete']>(),
    changeAgain: vi.fn<ComparisonsApi['changeAgain']>(),
  };
  const ask = vi.fn<ConfirmService['ask']>();
  const prepare = vi.fn<CostSheetOpener['prepare']>();
  let allowed: (code: string) => boolean = () => true;

  beforeEach(() => {
    for (const mock of Object.values(api)) {
      if (vi.isMockFunction(mock)) {
        mock.mockReset();
      }
    }
    api.preview.mockReturnValue(of(comparisonFigures({ stamp: 'stamp-2' })));
    ask.mockReset().mockResolvedValue(true);
    prepare.mockReset().mockResolvedValue(null);
    allowed = () => true;
    TestBed.configureTestingModule({
      providers: [
        provideRouter([]),
        exporterStub().provider,
        { provide: ComparisonsApi, useValue: api },
        { provide: RfqsApi, useValue: { units: () => of([{ id: 7, code: 'EA', name: 'Each' }]) } },
        { provide: PERMISSION_CHECKER, useValue: { can: (code: string) => allowed(code) } },
        { provide: ConfirmService, useValue: { ask } },
        { provide: CostSheetOpener, useValue: { prepare } },
      ],
    });
  });

  afterEach(() => TestBed.inject(ModalService).closeAll());

  async function settle() {
    for (let round = 0; round < 10; round++) {
      TestBed.tick();
      await Promise.resolve();
    }
  }

  /** The comparison's window, which is under any other that it opens. */
  const dialog = () => document.querySelector('[role="dialog"]') as HTMLElement;
  /** The window on top. */
  const top = () => [...document.querySelectorAll<HTMLElement>('[role="dialog"]')].at(-1) as HTMLElement;
  const toasts = () => TestBed.inject(NotificationService).toasts().map((toast) => toast.message);
  const alerts = () => [...dialog().querySelectorAll('erp-alert')].map((alert) => wordsOf(alert));
  const footer = () => [...dialog().querySelectorAll('button')].map((button) => textOf(button)).filter((name) => ['Save', 'Cancel', 'Close', 'Edit', 'Complete', 'Change again'].includes(name));
  const press = async (name: string, root: () => HTMLElement = dialog) => {
    buttonByName(root(), name).click();
    await settle();
  };
  const type = async (label: string, text: string) => {
    typeInto(fieldByLabel(dialog(), label), text);
    await settle();
  };
  /** The radio button of an item: the price of the supplier with that ID. */
  const radio = (item: number, supplier: string) =>
    [...dialog().querySelectorAll<HTMLInputElement>('input[type="radio"]')].find((each) => {
      const words = textOf(each.closest('label') as HTMLElement);
      return words.includes(`for item ${item},`) && words.includes(supplier);
    }) as HTMLInputElement;
  const choose = async (item: number, supplier: string) => {
    radio(item, supplier).click();
    await settle();
  };
  const reason = (item: number) => dialog().querySelector<HTMLTextAreaElement>(`textarea[aria-label="Reason for item ${item}"]`) as HTMLTextAreaElement;
  const workedOut = (times = 1) => vi.waitFor(() => expect(api.preview).toHaveBeenCalledTimes(times));

  /** What the server says when Example Supplies is chosen for the gasket, which is not the lowest. */
  const dearer = (overrides: Partial<ComparisonFigures> = {}) =>
    comparisonFigures({
      items: [gasket({ choice: 'supplier', chosenSupplierId: SUPPLIES, selectedSupplierId: SUPPLIES, needsReason: true }), valve(), bolt()],
      selectedTotal: 2442,
      stamp: 'stamp-1',
      ...overrides,
    });

  async function open(record: ComparisonDetail = comparisonDetail(), mode: 'edit' | 'view' = 'edit') {
    const ref = TestBed.inject(ModalService).open<ComparisonForm, ComparisonDetail, RecordModalData<ComparisonDetail>>(ComparisonForm, {
      title: 'Price comparison',
      mode,
      size: 'fullscreen',
      data: { id: record.id, record },
    });
    await vi.waitFor(() => expect(dialog()?.querySelector('erp-comparison-table')).toBeInstanceOf(HTMLElement));
    await settle();
    const saved = vi.fn();
    const closed = vi.fn();
    ref.saved.subscribe(saved);
    ref.closed.subscribe(closed);
    return { ref, saved, closed };
  }

  describe('looked at', () => {
    it('says what it is, what it is compared in and where the prices are from, and has nothing to change', async () => {
      await open(comparisonDetail({ remarks: 'For the shutdown' }), 'view');

      const words = wordsOf(dialog());
      for (const said of [
        'RFQ-26-00001', 'Gaskets, valves and bolts', 'Draft', 'SED-C001 · Example Gas Operations', '6000158172', 'by Ada Lovelace', 'Example Branch', 'Compared in USD',
        '1 EUR = 1.0859 USD, rate of 22 Dec 2026', 'Where the prices are from', 'SED-S014 · Muster Handels GmbH', 'SQ-26-00014',
      ]) {
        expect(words).toContain(said);
      }
      expect(dialog().querySelector('input')).toBeNull();
      expect(footer()).toEqual(['Edit', 'Close']);
      expect([...dialog().querySelectorAll('a')].map((link) => link.getAttribute('href'))).toContain('/operations/rfqs?view=7');
      expect(hasExportMenu(dialog(), MENU)).toBe(true);
      await expectNoAxeViolations(dialog());
    });

    it('is opened for changing with Edit', async () => {
      const { closed } = await open(comparisonDetail(), 'view');

      await press('Edit');

      expect(closed).toHaveBeenCalledOnce();
      expect(api.update).not.toHaveBeenCalled();
    });

    it('says of a completed one who completed it and what was pointed out then', async () => {
      await open(completedComparison({ figures: comparisonFigures({ toConfirm: [comparisonNote('expired', 'Supplier SED-S014: valid until 1 Dec 2026, which has passed.')] }) }), 'view');

      const words = wordsOf(dialog());
      expect(words).toContain('Completed 23 Dec 2026');
      expect(words).toContain('by Grace Hopper');
      expect(alerts()).toEqual(['Pointed out when it was completed Supplier SED-S014: valid until 1 Dec 2026, which has passed.']);
      expect(footer()).toEqual(['Change again', 'Close']);
    });

    it('leads nowhere the person may not go, and offers nothing the person may not do', async () => {
      const { priceComparison } = OPERATIONS_PERMISSIONS;
      allowed = (code) => code === priceComparison.view;
      await open(completedComparison(), 'view');

      expect(dialog().querySelector('a')).toBeNull();
      expect(footer()).toEqual(['Close']);
      expect(hasExportMenu(dialog(), MENU)).toBe(false);
    });
  });

  describe('changed', () => {
    it('has what a person decides in it, and the buttons for that', async () => {
      await open();

      expect((fieldByLabel(dialog(), 'Compare in') as HTMLInputElement).value).toBe('USD');
      expect(dialog().querySelectorAll('input[type="radio"]')).toHaveLength(8 + 6);
      expect(footer()).toEqual(['Complete', 'Cancel', 'Save']);
      expect(wordsOf(dialog())).toContain('The lowest price is selected for every item');
      expect(alerts()).toEqual([]);
      await expectNoAxeViolations(dialog());
    });

    it('has a choice worked out by the server, shows what comes of it and says the new total to who cannot see the table', async () => {
      await open();
      api.preview.mockReturnValue(of(dearer()));

      await choose(1, 'SED-S008');
      expect(radio(1, 'SED-S008').checked).toBe(true);
      await workedOut();
      await settle();

      expect(api.preview).toHaveBeenCalledExactlyOnceWith(5, expect.objectContaining({ currency: 'USD', lines: [expect.objectContaining({ key: 'rfq-101', choice: 'supplier', supplierId: SUPPLIES })] }));
      expect(wordsOf(dialog().querySelector('tfoot') as HTMLElement)).toContain('2,442.00');
      expect(dialog().querySelector('[role="status"].visually-hidden')?.textContent).toBe('Selected: USD 2,442.00 for 3 of 3 items.');
      expect(reason(1).placeholder).toBe('Why not the lowest price?');
    });

    it('asks for the currency while there is none, and names the ones that are quoted in', async () => {
      await open(comparisonDetail({ figures: figuresWithoutCurrency() }));

      expect(alerts()[0]).toBe('Choose the currency to compare in, and the prices are worked out in it. The suppliers quote in EUR and USD.');
      expect(wordsOf(dialog())).not.toContain('The lowest price is selected');
      expect(alerts()).toContain('Before it can be completed Choose the currency of the comparison.');

      await type('Compare in', 'usd');
      await workedOut();
      expect(api.preview.mock.calls[0][1]).toMatchObject({ currency: 'USD' });
    });

    it('says why the prices could not be worked out, keeps the ones before, and tries again', async () => {
      await open();
      api.preview.mockReturnValue(refusal(400, 'validation_failed', 'Not valid.', { currency: ['There is no currency XYZ.'] }));

      await type('Compare in', 'XYZ');
      await workedOut();
      await settle();
      expect(alerts()[0]).toContain('The prices could not be worked out There is no currency XYZ. What is shown is from before your last change.');

      api.preview.mockReturnValue(of(comparisonFigures({ currency: 'XYZ' })));
      await press('Try again');
      await workedOut(2);
      await settle();
      expect(alerts()).toEqual([]);
    });

    it('changes a quantity in a window of its own, and has that worked out', async () => {
      await open();

      await press('Change the quantity or unit of item 1');
      await vi.waitFor(() => expect(textOf(top())).toContain('Quantity of item 1'));
      typeInto(fieldByLabel(top(), 'Quantity'), '12');
      buttonByName(top(), 'Put in the table').click();

      await workedOut();
      expect(api.preview.mock.calls[0][1].lines).toEqual([{ key: 'rfq-101', quantity: 12, unitId: 7, choice: 'lowest', supplierId: null, reason: null }]);
    });

    it('makes no file of what is not saved, and leads nowhere while something would be lost', async () => {
      await open();
      expect(hasExportMenu(dialog(), MENU)).toBe(true);
      expect(dialog().querySelector('a')).not.toBeNull();

      await type('Remarks', 'For the shutdown');

      expect(hasExportMenu(dialog(), MENU)).toBe(false);
      expect(dialog().querySelector('a')).toBeNull();
    });

    it('takes the rates of the day as the source says them now', async () => {
      await open();
      await type('1 EUR in USD', '1.2');
      await workedOut();
      api.preview.mockReturnValue(of(comparisonFigures({ rates: [comparisonRate({ todays: 1.0902 })] })));

      await press("Use today's rates");
      await vi.waitFor(() => expect((fieldByLabel(dialog(), '1 EUR in USD') as HTMLInputElement).value).toBe('1.0902'));

      await vi.waitFor(() => expect(api.preview.mock.calls.at(-1)?.[1].rates).toEqual([{ currency: 'EUR', rate: null }]));
    });

    it('says that the rates of the day could not be read, and leaves them as they are', async () => {
      await open();
      api.preview.mockReturnValue(of(comparisonFigures({ rates: [comparisonRate({ todays: null })] })));

      await press("Use today's rates");
      await vi.waitFor(() => expect(alerts()[0]).toContain("Today's rates could not be read"));

      expect((fieldByLabel(dialog(), '1 EUR in USD') as HTMLInputElement).value).toBe('1.0859');
    });
  });

  describe('saving', () => {
    it('sends what was decided with the version it was read at, and closes', async () => {
      const { closed } = await open();
      api.preview.mockReturnValue(of(dearer()));
      api.update.mockReturnValue(of(comparisonDetail({ version: 32 })));
      await choose(1, 'SED-S008');
      typeInto(reason(1), 'In stock');
      await type('Remarks', 'For the shutdown');

      await press('Save');

      await vi.waitFor(() => expect(closed).toHaveBeenCalledWith(expect.objectContaining({ version: 32 })));
      expect(api.update).toHaveBeenCalledExactlyOnceWith(5, {
        currency: 'USD',
        rates: [],
        remarks: 'For the shutdown',
        lines: [{ key: 'rfq-101', quantity: 10, unitId: 7, choice: 'supplier', supplierId: SUPPLIES, reason: 'In stock' }],
        version: 31,
      });
      expect(toasts()).toContain('PC-26-00001 saved.');
    });

    it('sends nothing when nothing was changed', async () => {
      const { closed } = await open();

      await press('Save');

      await vi.waitFor(() => expect(closed).toHaveBeenCalledOnce());
      expect(api.update).not.toHaveBeenCalled();
      expect(toasts()).toEqual([]);
    });

    it('says beside the field what the server refused', async () => {
      const { closed } = await open();
      api.preview.mockReturnValue(of(dearer()));
      api.update.mockReturnValue(refusal(400, 'validation_failed', 'Not valid.', { 'lines[0].reason': ['Say it in fewer words.'], 'lines[0].quantity': ['Enter more than 0.'] }));
      await choose(1, 'SED-S008');

      await press('Save');

      await vi.waitFor(() => expect(textOf(reason(1).closest('.field') as HTMLElement)).toContain('Say it in fewer words.'));
      expect(textOf(dialog())).toContain('Item 1: Enter more than 0.');
      expect(closed).not.toHaveBeenCalled();
    });

    it('says that somebody else changed it, and that nothing was saved', async () => {
      const { closed } = await open();
      api.update.mockReturnValue(refusal(409, 'conflict.stale_record', 'The record was changed.'));
      await type('Remarks', 'For the shutdown');

      await press('Save');

      await vi.waitFor(() => expect(textOf(dialog())).toMatch(/changed/));
      expect(closed).not.toHaveBeenCalled();
      expect(fieldByLabel(dialog(), 'Remarks').value).toBe('For the shutdown');
    });
  });

  describe('completing', () => {
    it('sends what is on screen with the stamp of its figures, and then shows what was kept', async () => {
      const { saved, closed } = await open();
      api.complete.mockReturnValue(of(completedComparison()));

      await press('Complete');
      await vi.waitFor(() => expect(footer()).toEqual(['Change again', 'Close']));

      expect(ask).not.toHaveBeenCalled();
      expect(api.complete).toHaveBeenCalledExactlyOnceWith(5, { currency: 'USD', rates: [], remarks: null, lines: [], version: 31, stamp: 'stamp-1', acknowledged: false });
      expect(alerts()[0]).toBe('This price comparison is completed, so it stays as it is. Choose Change again to change it.');
      expect(dialog().querySelector('input')).toBeNull();
      expect(saved).toHaveBeenCalledExactlyOnceWith(expect.objectContaining({ status: 'completed' }));
      expect(closed).not.toHaveBeenCalled();
      expect(toasts()).toContain('PC-26-00001 is completed.');
      await expectNoAxeViolations(dialog());
    });

    it('asks first about whatever is pointed out, and does nothing without a yes', async () => {
      const points = [comparisonNote('expired', 'Supplier SED-S014: valid until 1 Dec 2026, which has passed.'), comparisonNote('nobody_quoted', 'Nobody has given a price for item 4.')];
      await open(comparisonDetail({ figures: comparisonFigures({ toConfirm: points }) }));
      expect(alerts()).toEqual([`Look at this before it is completed ${points.map((point) => point.message).join(' ')}`]);
      ask.mockResolvedValueOnce(false);

      await press('Complete');
      expect(ask).toHaveBeenCalledExactlyOnceWith(expect.objectContaining({ title: 'Complete PC-26-00001?', points: points.map((point) => point.message), confirmLabel: 'Complete', cancelLabel: 'Not yet' }));
      expect(api.complete).not.toHaveBeenCalled();

      api.complete.mockReturnValue(of(completedComparison()));
      await press('Complete');
      await vi.waitFor(() => expect(api.complete).toHaveBeenCalledExactlyOnceWith(5, expect.objectContaining({ acknowledged: true })));
    });

    it('waits for the figures of the last choice before it asks or sends anything', async () => {
      await open();
      const answer = new Subject<ComparisonFigures>();
      api.preview.mockReturnValue(answer);
      api.complete.mockReturnValue(of(completedComparison()));
      await choose(1, 'SED-S008');
      typeInto(reason(1), 'In stock');

      await press('Complete');
      await workedOut();
      expect(api.complete).not.toHaveBeenCalled();

      answer.next(dearer({ stamp: 'stamp-3' }));
      await vi.waitFor(() => expect(api.complete).toHaveBeenCalledExactlyOnceWith(5, expect.objectContaining({ stamp: 'stamp-3' })));
    });

    it('leads to what is still to be decided', async () => {
      await open(comparisonDetail({ figures: comparisonFigures({ problems: [comparisonNote('undecided', 'Choose a supplier for item 2.')] }) }));

      await press('Complete');

      await vi.waitFor(() => expect(wordsOf(document.activeElement as HTMLElement)).toBe('Before it can be completed Choose a supplier for item 2.'));
      expect(api.complete).not.toHaveBeenCalled();
    });

    it('leads to the reason that is missing', async () => {
      await open(comparisonDetail({ figures: dearer() }));

      await press('Complete');

      await vi.waitFor(() => expect(document.activeElement).toBe(reason(1)));
      expect(reason(1).getAttribute('aria-invalid')).toBe('true');
      expect(api.complete).not.toHaveBeenCalled();
    });

    it('shows the new prices when one has changed meanwhile, and completes nothing', async () => {
      await open();
      api.complete.mockReturnValue(refusal(409, 'price_comparison.prices_changed', 'A price has changed since you looked. Look at the prices again.'));
      api.preview.mockReturnValue(of(comparisonFigures({ selectedTotal: 2500, stamp: 'stamp-7' })));

      await press('Complete');
      await vi.waitFor(() => expect(wordsOf(dialog().querySelector('tfoot') as HTMLElement)).toContain('2,500.00'));

      expect(alerts()[0]).toContain('A price has changed since you looked.');
      expect(footer()).toEqual(['Complete', 'Cancel', 'Save']);

      api.complete.mockReturnValue(of(completedComparison()));
      await press('Complete');
      await vi.waitFor(() => expect(api.complete).toHaveBeenLastCalledWith(5, expect.objectContaining({ stamp: 'stamp-7' })));
    });

    it('shows what somebody else has done to it when nothing would be lost by that', async () => {
      await open();
      api.complete.mockReturnValue(refusal(409, 'price_comparison.completed', 'PC-26-00001 is completed already.'));
      api.get.mockReturnValue(of(completedComparison()));

      await press('Complete');
      await vi.waitFor(() => expect(footer()).toEqual(['Change again', 'Close']));

      expect(alerts().join(' ')).toContain('PC-26-00001 is completed already.');
    });

    it('keeps what was decided when somebody else has changed it, and says so', async () => {
      await open();
      api.complete.mockReturnValue(refusal(409, 'conflict.stale_record', 'The record was changed.'));
      await type('Remarks', 'For the shutdown');

      await press('Complete');
      await vi.waitFor(() => expect(alerts()[0]).toContain('your changes were not saved'));

      expect(api.get).not.toHaveBeenCalled();
      expect(fieldByLabel(dialog(), 'Remarks').value).toBe('For the shutdown');
    });
  });

  describe('changing a completed one again', () => {
    it('makes it a draft after a yes, which can be changed where it is', async () => {
      const { saved } = await open(completedComparison());
      api.changeAgain.mockReturnValue(of(comparisonDetail({ version: 33 })));

      await press('Change again');
      await vi.waitFor(() => expect(footer()).toEqual(['Complete', 'Cancel', 'Save']));

      expect(ask).toHaveBeenCalledExactlyOnceWith(expect.objectContaining({ title: 'Change PC-26-00001 again?', confirmLabel: 'Change again' }));
      expect(api.changeAgain).toHaveBeenCalledExactlyOnceWith(5);
      expect(saved).toHaveBeenCalledExactlyOnceWith(expect.objectContaining({ status: 'draft' }));
      expect(toasts()).toContain('PC-26-00001 is a draft again.');
    });

    it('opens one that was only looked at for changing', async () => {
      const { closed } = await open(completedComparison(), 'view');
      api.changeAgain.mockReturnValue(of(comparisonDetail({ version: 33 })));

      await press('Change again');

      await vi.waitFor(() => expect(closed).toHaveBeenCalledOnce());
      expect(api.changeAgain).toHaveBeenCalledOnce();
    });

    it('is not done without a yes, and says why it could not be', async () => {
      await open(completedComparison());
      ask.mockResolvedValueOnce(false);
      await press('Change again');
      expect(api.changeAgain).not.toHaveBeenCalled();

      api.changeAgain.mockReturnValue(refusal(503, 'service.unavailable', 'The service is not available.'));
      await press('Change again');
      await vi.waitFor(() => expect(alerts()).toContain('The service is not available.'));
      expect(footer()).toEqual(['Change again', 'Close']);
    });
  });

  describe('going on to the cost sheet', () => {
    const PREPARE = 'Prepare cost sheet';
    const canPrepare = () => [...dialog().querySelectorAll('button')].some((button) => textOf(button) === PREPARE);
    /** As the person is told of it who may see the RFQ and the comparison: there is no cost sheet yet. */
    const withoutCostSheet = costChain().slice(0, 2);

    it('makes the cost sheet of the RFQ from a completed comparison', async () => {
      await open(completedComparison({ chain: withoutCostSheet }), 'view');

      await press(PREPARE);

      expect(prepare).toHaveBeenCalledExactlyOnceWith(7);
      expect(alerts()).toEqual([]);
    });

    it('says why there can be none', async () => {
      prepare.mockResolvedValue('RFQ-26-00001 has CS-26-00009 already.');
      await open(completedComparison({ chain: withoutCostSheet }));

      await press(PREPARE);

      await vi.waitFor(() => expect(alerts()).toContain('RFQ-26-00001 has CS-26-00009 already.'));
      expect(canPrepare()).toBe(true);
    });

    it('is not offered on a draft, on a deleted one, or to somebody who may not add cost sheets', async () => {
      const closeAll = async () => {
        TestBed.inject(ModalService).closeAll();
        await vi.waitFor(() => expect(dialog()).toBeNull());
      };
      await open(comparisonDetail({ chain: withoutCostSheet }));
      expect(canPrepare()).toBe(false);
      await closeAll();
      await open(completedComparison({ chain: [], isDeleted: true }), 'view');
      expect(canPrepare()).toBe(false);
      await closeAll();

      allowed = (code) => code !== OPERATIONS_PERMISSIONS.costSheet.create;
      await open(completedComparison({ chain: withoutCostSheet }), 'view');
      expect(canPrepare()).toBe(false);
    });

    it('leads to the one that is there instead, and says the RFQ and the status once', async () => {
      await open(completedComparison({ chain: costChain('submitted') }), 'view');

      expect(canPrepare()).toBe(false);
      const steps = [...dialog().querySelectorAll('ol[aria-label="From the RFQ on"] > li')];
      expect(steps.map((step) => wordsOf(step))).toEqual(['RFQ RFQ-26-00001 Approved', 'Price comparison PC-26-00001 Completed', 'Cost sheet CS-26-00001 Waiting for approval']);
      expect(steps[2].querySelector('a')?.getAttribute('href')).toBe('/operations/cost-sheets?view=9');
      const facts = [...dialog().querySelectorAll('dt')].map((term) => textOf(term));
      expect(facts).toContain('Title');
      expect(facts).not.toContain('RFQ');
      expect(facts).not.toContain('Status');
      await expectNoAxeViolations(dialog());
    });
  });

  describe('its versions', () => {
    const versions = [
      { number: 1, settledAt: null, settledByName: null },
      { number: 0, settledAt: '2026-12-23T08:15:00+00:00', settledByName: 'Ada Lovelace' },
    ];

    it('leaves the one before to be looked at, and nothing else', async () => {
      api.get.mockReturnValue(of(completedComparison({ latestRevision: 1, versions })));
      await open(comparisonDetail({ revision: 1, latestRevision: 1, versions }));

      (dialog().querySelector('erp-version-choice button') as HTMLElement).click();
      await vi.waitFor(() => expect(document.querySelectorAll('[role="option"]')).toHaveLength(2));
      (document.querySelectorAll('[role="option"]')[1] as HTMLElement).click();
      await settle();

      expect(api.get).toHaveBeenCalledExactlyOnceWith(5, 0);
      expect(alerts().join()).toContain('There is a later version, so this one is only kept to be looked at.');
      expect(footer()).toEqual(['Close']);
    });

    it('is locked once the proposal has ended', async () => {
      await open(completedComparison({ status: 'not_accepted' }));

      expect(footer()).toEqual(['Close']);
      expect(alerts().join()).toContain('The customer did not accept the proposal, so this price comparison is locked.');
    });
  });

  describe('when it cannot be changed', () => {
    it('says that the person may only look', async () => {
      allowed = (code) => code === OPERATIONS_PERMISSIONS.priceComparison.view;
      await open();

      expect(alerts()[0]).toBe('You can look at this price comparison. You may not change it.');
      expect(dialog().querySelector('input')).toBeNull();
      expect(footer()).toEqual(['Close']);
    });

    it('says that a deleted one stays as it is', async () => {
      await open(completedComparison({ isDeleted: true }));

      expect(alerts()[0]).toBe('This price comparison is deleted, so it cannot be changed.');
      expect(footer()).toEqual(['Close']);
      expect(wordsOf(dialog())).toContain('Status Deleted');
    });
  });

  it('says beside a rate what is wrong with it, and completes nothing while it is', async () => {
    await open();
    await type('1 EUR in USD', '1,2');

    await press('Complete');

    const field = fieldByLabel(dialog(), '1 EUR in USD') as HTMLInputElement;
    await vi.waitFor(() => expect(wordsUnder(field)).toBe('Enter a rate above zero, such as 1.0859.'));
    expect(document.activeElement).toBe(field);
    expect(api.preview).not.toHaveBeenCalled();
    expect(api.complete).not.toHaveBeenCalled();
  });
});
