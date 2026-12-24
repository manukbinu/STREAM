import { TestBed } from '@angular/core/testing';
import { provideRouter } from '@angular/router';
import { ApiError } from '@erp/core';
import { ConfirmService, ModalService, NotificationService, PERMISSION_CHECKER, type RecordModalData } from '@erp/ui';
import { Subject, of, throwError } from 'rxjs';
import { afterEach, beforeEach, vi } from 'vitest';
import { expectNoAxeViolations } from '../../../../testing/axe';
import { comparisonRate } from '../../../../testing/comparison';
import {
  HANDLING,
  INSURANCE,
  SHIPPING,
  approvedCostSheet,
  costChain,
  costFigures,
  costNote,
  costSheetDetail,
  figuresWithItsOwn,
  newFigures,
  returnedCostSheet,
  submittedCostSheet,
} from '../../../../testing/cost-sheet';
import { buttonByName, fieldByLabel, textOf, typeInto, wordsOf } from '../../../../testing/dom';
import { exporterStub, hasExportMenu } from '../../../../testing/export';
import { chooseOption } from '../../../../testing/financial';
import { wordsUnder } from '../../../../testing/item-lines';
import { ChargeTypesApi } from '../charge-types/charge-types-api';
import { OPERATIONS_PERMISSIONS } from '../permissions';
import { CostSheetForm } from './cost-sheet-form';
import type { CostFigures, CostSheetDetail } from './cost-sheet-models';
import { ProposalOpener } from '../proposals/proposal-opener';
import { CostSheetsApi } from './cost-sheets-api';

const MENU = 'Print or export this cost sheet';
const SHIPPING_243 = { chargeTypeId: SHIPPING.id, description: null, basis: 'amount', value: 243, currency: 'USD' };
const refusal = (status: number, code: string, message: string, errors: Record<string, string[]> = {}) => throwError(() => new ApiError(status, code, message, errors));

describe('CostSheetForm', () => {
  const api = {
    address: () => '/api/v1/operations/cost-sheets',
    get: vi.fn<CostSheetsApi['get']>(),
    preview: vi.fn<CostSheetsApi['preview']>(),
    update: vi.fn<CostSheetsApi['update']>(),
    submit: vi.fn<CostSheetsApi['submit']>(),
    approve: vi.fn<CostSheetsApi['approve']>(),
    sendBack: vi.fn<CostSheetsApi['sendBack']>(),
    changeAgain: vi.fn<CostSheetsApi['changeAgain']>(),
  };
  const choices = vi.fn<ChargeTypesApi['choices']>();
  const ask = vi.fn<ConfirmService['ask']>();
  const askReason = vi.fn<ConfirmService['askReason']>();
  const prepare = vi.fn<ProposalOpener['prepare']>();
  let allowed: (code: string) => boolean = () => true;

  beforeEach(() => {
    for (const mock of Object.values(api)) {
      if (vi.isMockFunction(mock)) {
        mock.mockReset();
      }
    }
    api.preview.mockReturnValue(of(costFigures({ stamp: 'stamp-2' })));
    choices.mockReset().mockReturnValue(of([SHIPPING, HANDLING, INSURANCE]));
    ask.mockReset().mockResolvedValue(true);
    askReason.mockReset().mockResolvedValue('Ask Sample Trading for a better price first.');
    prepare.mockReset().mockResolvedValue(null);
    allowed = () => true;
    TestBed.configureTestingModule({
      providers: [
        provideRouter([]),
        exporterStub().provider,
        { provide: CostSheetsApi, useValue: api },
        { provide: ChargeTypesApi, useValue: { choices } },
        { provide: PERMISSION_CHECKER, useValue: { can: (code: string) => allowed(code) } },
        { provide: ConfirmService, useValue: { ask, askReason } },
        { provide: ProposalOpener, useValue: { prepare } },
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

  /** The cost sheet's window, which is under any other that it opens. */
  const dialog = () => document.querySelector('[role="dialog"]') as HTMLElement;
  /** The window on top. */
  const top = () => [...document.querySelectorAll<HTMLElement>('[role="dialog"]')].at(-1) as HTMLElement;
  const toasts = () => TestBed.inject(NotificationService).toasts().map((toast) => toast.message);
  const alerts = () => [...dialog().querySelectorAll('erp-alert')].map((alert) => wordsOf(alert));
  const ACTIONS = ['Save', 'Cancel', 'Close', 'Edit', 'Submit for approval', 'Approve', 'Return', 'Change again'];
  const footer = () => [...dialog().querySelectorAll('button')].map((button) => textOf(button)).filter((name) => ACTIONS.includes(name));
  const press = async (name: string, root: () => HTMLElement = dialog) => {
    buttonByName(root(), name).click();
    await settle();
  };
  const field = (label: string, root: ParentNode = dialog()) => fieldByLabel(root, label) as HTMLInputElement;
  const type = async (label: string, text: string, root?: ParentNode) => {
    typeInto(field(label, root), text);
    await settle();
  };
  const charge = (number: number) => dialog().querySelector(`[role="group"][aria-label="Charge ${number}"]`) as HTMLElement;
  const sums = () => wordsOf(dialog().querySelector('erp-cost-table tfoot') as HTMLElement);
  const workedOut = (times = 1) => vi.waitFor(() => expect(api.preview).toHaveBeenCalledTimes(times));

  async function open(record: CostSheetDetail = costSheetDetail(), mode: 'edit' | 'view' = 'edit') {
    const ref = TestBed.inject(ModalService).open<CostSheetForm, CostSheetDetail, RecordModalData<CostSheetDetail>>(CostSheetForm, {
      title: 'Cost sheet',
      mode,
      size: 'fullscreen',
      data: { id: record.id, record },
    });
    await vi.waitFor(() => expect(dialog()?.querySelector('erp-cost-table')).toBeInstanceOf(HTMLElement));
    await settle();
    const saved = vi.fn();
    const closed = vi.fn();
    ref.saved.subscribe(saved);
    ref.closed.subscribe(closed);
    return { ref, saved, closed };
  }

  describe('looked at', () => {
    it('says what it is, what is charged and at what profit, and has nothing to change', async () => {
      await open(costSheetDetail({ remarks: 'For the shutdown', figures: figuresWithItsOwn() }), 'view');

      const words = wordsOf(dialog());
      for (const said of [
        'Title Gaskets, valves and bolts', 'Customer SED-C001 · Example Gas Operations', "Customer's RFQ number 6000158172", 'by Ada Lovelace', 'Example Branch', 'Profit 10% of cost and charges',
        '1 EUR = 1.0702 USD, rate of 22 Dec 2026', 'Charges for the whole RFQ', 'USD 243.00', 'The customer never sees a supplier, a cost, a charge or the profit.', 'For the shutdown',
      ]) {
        expect(words).toContain(said);
      }
      expect(sums()).toContain('3,061.00');
      expect(dialog().querySelector('input')).toBeNull();
      expect(footer()).toEqual(['Edit', 'Close']);
      expect(hasExportMenu(dialog(), MENU)).toBe(true);
      expect(choices).not.toHaveBeenCalled();
      await expectNoAxeViolations(dialog());
    });

    it('shows the way it came, from the RFQ to this sheet, and leads there', async () => {
      await open(costSheetDetail(), 'view');

      const steps = [...dialog().querySelectorAll('ol[aria-label="From the RFQ on"] > li')];
      expect(steps.map((step) => wordsOf(step))).toEqual(['RFQ RFQ-26-00001 Approved', 'Price comparison PC-26-00001 Completed', 'Cost sheet CS-26-00001 Draft']);
      expect(steps.map((step) => step.querySelector('a')?.getAttribute('href'))).toEqual(['/operations/rfqs?view=7', '/operations/price-comparisons?view=5', undefined]);
      expect(steps[2].getAttribute('aria-current')).toBe('step');
    });

    it('says the numbers itself where the person may not see the RFQ or the comparison', async () => {
      await open(costSheetDetail({ chain: [{ kind: 'cost_sheet', id: 9, number: 'CS-26-00001', status: 'draft' }] }), 'view');

      expect(wordsOf(dialog())).toContain('RFQ RFQ-26-00001');
      expect(wordsOf(dialog())).toContain('Price comparison PC-26-00001');
      expect(dialog().querySelector('a')).toBeNull();
    });

    it('is opened for changing with Edit', async () => {
      const { closed } = await open(costSheetDetail(), 'view');

      await press('Edit');

      expect(closed).toHaveBeenCalledOnce();
      expect(api.update).not.toHaveBeenCalled();
    });

    it('says that nobody has entered the profit', async () => {
      await open(costSheetDetail({ figures: newFigures() }), 'view');

      expect(wordsOf(dialog())).toContain('Profit Not entered yet');
      expect(wordsOf(dialog())).toContain('No charges for the whole RFQ.');
      expect(alerts()).toEqual(['Before it can be submitted Enter the profit percentage, or 0 for none.']);
    });

    it('offers nothing the person may not do', async () => {
      allowed = (code) => code === OPERATIONS_PERMISSIONS.costSheet.view;
      await open(approvedCostSheet(), 'view');

      expect(footer()).toEqual(['Close']);
      expect(hasExportMenu(dialog(), MENU)).toBe(false);
    });

    it('opens what was set for one item, to be read', async () => {
      await open(submittedCostSheet({ figures: figuresWithItsOwn({ stamp: '' }) }), 'view');

      await press('See the charges and profit of item 2');
      await vi.waitFor(() => expect(textOf(top())).toContain('Charges and profit of item 2'));

      expect(wordsOf(top())).toContain('Handling Crating for sea freight EUR 50.00 53.51');
      expect(wordsOf(top())).toContain('Profit 12.5%, set for this item');
      expect(top().querySelector('input')).toBeNull();
    });
  });

  describe('changed', () => {
    it('has what a person enters in it, and the buttons for that', async () => {
      await open();

      expect(field('Profit (%)').value).toBe('10');
      expect(field('Amount', charge(1)).value).toBe('243');
      expect(footer()).toEqual(['Submit for approval', 'Cancel', 'Save']);
      expect(alerts()).toEqual([]);
      await expectNoAxeViolations(dialog());
    });

    it('has the profit worked out by the server, shows what comes of it and says the new total to who cannot see the table', async () => {
      await open(costSheetDetail({ figures: newFigures() }));
      expect(alerts()).toEqual(['Before it can be submitted Enter the profit percentage, or 0 for none.']);
      expect(field('Profit (%)').value).toBe('');
      api.preview.mockReturnValue(of(costFigures({ charges: [], chargesTotal: 0, profit: 243, total: 2673 })));

      await type('Profit (%)', '10');
      await workedOut();
      await settle();

      expect(api.preview).toHaveBeenCalledExactlyOnceWith(9, { profitPercent: 10, charges: [], items: [], rates: [], remarks: null });
      expect(sums()).toContain('2,673.00');
      expect(dialog().querySelector('[role="status"].visually-hidden')?.textContent).toBe('Total: USD 2,673.00 for 3 of 3 items.');
      expect(alerts()).toEqual([]);
    });

    it('takes a charge in another currency: its rate gets a field of its own, and it says what it comes to', async () => {
      await open();
      api.preview.mockReturnValue(
        of(costFigures({ rates: [comparisonRate({ rate: 1.0702 })], charges: [...costFigures().charges, { chargeTypeId: HANDLING.id, chargeTypeName: 'Handling', description: null, basis: 'amount', value: 50, currency: 'EUR', decimals: 2, amount: 53.51 }] })),
      );

      await press('Add charge');
      await chooseOption(charge(2), 'Type', 'Handling');
      await type('Currency', 'eur', charge(2));
      await type('Amount', '50', charge(2));
      await vi.waitFor(() => expect(api.preview.mock.calls.at(-1)?.[1].charges).toEqual([SHIPPING_243, { chargeTypeId: HANDLING.id, description: null, basis: 'amount', value: 50, currency: 'EUR' }]));
      await settle();

      expect(wordsUnder(field('Amount', charge(2)))).toBe('= USD 53.51');
      expect(field('1 EUR in USD').value).toBe('1.0702');
      expect(wordsUnder(field('1 EUR in USD'))).toBe('Rate of 22 Dec 2026');
    });

    it('sets the charges and the profit of one item in a window of its own, and has them worked out', async () => {
      await open();
      api.preview.mockReturnValue(of(figuresWithItsOwn()));

      await press('Set the charges and profit of item 2');
      await vi.waitFor(() => expect(textOf(top())).toContain('Charges and profit of item 2'));
      await type('Profit for this item (%)', '12.5', top());
      buttonByName(top(), 'Put in the table').click();

      await workedOut();
      await settle();
      expect(api.preview.mock.calls[0][1].items).toEqual([{ key: 'rfq-102', profitPercent: 12.5, charges: [] }]);
      expect(sums()).toContain('3,061.00');
      expect(api.update).not.toHaveBeenCalled();
    });

    it('works nothing out when the item\'s window is closed without anything', async () => {
      await open();
      await press('Set the charges and profit of item 2');
      await vi.waitFor(() => expect(textOf(top())).toContain('Charges and profit of item 2'));

      buttonByName(top(), 'Cancel').click();
      await vi.waitFor(() => expect(top()).toBe(dialog()));

      expect(api.preview).not.toHaveBeenCalled();
      expect(hasExportMenu(dialog(), MENU)).toBe(true);
    });

    it('says why the figures could not be worked out and about which charge, keeps the ones before, and tries again', async () => {
      await open();
      api.preview.mockReturnValue(refusal(400, 'validation_failed', 'Not valid.', { 'charges[0].currency': ['There is no currency XYZ.'] }));

      await type('Currency', 'XYZ', charge(1));
      await workedOut();
      await settle();
      expect(alerts()[0]).toContain('The figures could not be worked out Charge 1: There is no currency XYZ. What is shown is from before your last change.');
      expect(sums()).toContain('2,940.30');

      api.preview.mockReturnValue(of(costFigures({ total: 3000 })));
      await press('Try again');
      await workedOut(2);
      await settle();
      expect(alerts()).toEqual([]);
      expect(sums()).toContain('3,000.00');
    });

    it('makes no file of what is not saved, and leads nowhere while something would be lost', async () => {
      await open();
      expect(hasExportMenu(dialog(), MENU)).toBe(true);
      expect(dialog().querySelector('a')).not.toBeNull();

      await type('Remarks', 'For the shutdown');

      expect(hasExportMenu(dialog(), MENU)).toBe(false);
      expect(dialog().querySelector('a')).toBeNull();
    });

    it('takes the rates of the day as the source says them now, and says when they could not be read', async () => {
      await open(costSheetDetail({ figures: figuresWithItsOwn() }));
      api.preview.mockReturnValue(of(figuresWithItsOwn({ rates: [comparisonRate({ rate: 1.0702, todays: 1.0902 })] })));

      await press("Use today's rates");
      await vi.waitFor(() => expect(field('1 EUR in USD').value).toBe('1.0902'));
      await vi.waitFor(() => expect(api.preview.mock.calls.at(-1)?.[1].rates).toEqual([{ currency: 'EUR', rate: null }]));
      await settle();

      api.preview.mockReturnValue(of(figuresWithItsOwn({ rates: [comparisonRate({ todays: null })] })));
      await press("Use today's rates");
      await vi.waitFor(() => expect(alerts()[0]).toContain("Today's rates could not be read"));
    });

    it('says to whoever fills it in what the approver will be told', async () => {
      await open(costSheetDetail({ figures: costFigures({ notes: [costNote('not_lowest', 'The lowest price is not selected for item 1. The reason stands there.')] }) }));

      expect(alerts()).toEqual(['Whoever approves it is told The lowest price is not selected for item 1. The reason stands there.']);
    });

    it('still opens when the charge types could not be read', async () => {
      choices.mockReturnValue(refusal(503, 'service.unavailable', 'The service is not available.'));
      await open();

      expect(textOf(charge(1).querySelector('[role="combobox"]') as HTMLElement)).toBe('Shipping');
      expect(alerts()).toEqual([]);
    });
  });

  describe('saving', () => {
    it('sends what was entered with the version it was read at, and closes', async () => {
      const { closed } = await open();
      api.update.mockReturnValue(of(costSheetDetail({ version: 45 })));
      await type('Profit (%)', '12.5');
      await type('Remarks', ' For the shutdown ');

      await press('Save');

      await vi.waitFor(() => expect(closed).toHaveBeenCalledWith(expect.objectContaining({ version: 45 })));
      expect(api.update).toHaveBeenCalledExactlyOnceWith(9, { profitPercent: 12.5, charges: [SHIPPING_243], items: [], rates: [], remarks: 'For the shutdown', version: 41 });
      expect(toasts()).toContain('CS-26-00001 saved.');
    });

    it('sends nothing when nothing was changed', async () => {
      const { closed } = await open();

      await press('Save');

      await vi.waitFor(() => expect(closed).toHaveBeenCalledOnce());
      expect(api.update).not.toHaveBeenCalled();
      expect(toasts()).toEqual([]);
    });

    it('is not done while a charge is only half filled in, and leads there', async () => {
      const { closed } = await open();
      await type('Amount', '', charge(1));

      await press('Save');

      await vi.waitFor(() => expect(wordsUnder(field('Amount', charge(1)))).toBe('Enter the amount.'));
      await vi.waitFor(() => expect(document.activeElement).toBe(field('Amount', charge(1))));
      expect(api.update).not.toHaveBeenCalled();
      expect(closed).not.toHaveBeenCalled();
    });

    it('says beside the box, or above the form, what the server refused', async () => {
      const { closed } = await open();
      api.update.mockReturnValue(
        refusal(400, 'validation_failed', 'Not valid.', { 'charges[0].value': ['USD has two decimals.'], charges: ['A charge type is no longer available.'], 'items[0].profitPercent': ['Enter 0 or more.'] }),
      );
      await press('Set the charges and profit of item 2');
      await vi.waitFor(() => expect(textOf(top())).toContain('Charges and profit of item 2'));
      await type('Profit for this item (%)', '5', top());
      buttonByName(top(), 'Put in the table').click();
      await vi.waitFor(() => expect(top()).toBe(dialog()));

      await press('Save');

      await vi.waitFor(() => expect(wordsUnder(field('Amount', charge(1)))).toBe('USD has two decimals.'));
      expect(textOf(dialog())).toContain('A charge type is no longer available.');
      expect(textOf(dialog())).toContain('Item 2: Enter 0 or more.');
      expect(closed).not.toHaveBeenCalled();
    });

    it('says that somebody else changed it, and that nothing was saved', async () => {
      const { closed } = await open();
      api.update.mockReturnValue(refusal(409, 'conflict.stale_record', 'The record was changed.'));
      await type('Remarks', 'For the shutdown');

      await press('Save');

      await vi.waitFor(() => expect(textOf(dialog())).toMatch(/changed/));
      expect(closed).not.toHaveBeenCalled();
      expect(field('Remarks').value).toBe('For the shutdown');
    });
  });

  describe('submitting', () => {
    it('sends what is on screen with the stamp of its figures, and then only shows it, waiting', async () => {
      const { saved, closed } = await open();
      api.submit.mockReturnValue(of(submittedCostSheet()));

      await press('Submit for approval');
      await vi.waitFor(() => expect(footer()).toEqual(['Change again', 'Close']));

      expect(api.submit).toHaveBeenCalledExactlyOnceWith(9, { profitPercent: 10, charges: [SHIPPING_243], items: [], rates: [], remarks: null, version: 41, stamp: 'stamp-1' });
      expect(alerts()[0]).toMatch(/^Waiting for approval by Sales managers\. Submitted by Ada Lovelace on 23 Dec 2026, \d\d:\d\d\. Choose Change again to change it\.$/);
      expect(dialog().querySelector('input')).toBeNull();
      expect(saved).toHaveBeenCalledExactlyOnceWith(expect.objectContaining({ status: 'submitted' }));
      expect(closed).not.toHaveBeenCalled();
      expect(toasts()).toContain('CS-26-00001 is submitted for approval.');
      await expectNoAxeViolations(dialog());
    });

    it('waits for the figures of the last thing that was entered', async () => {
      await open();
      const answer = new Subject<CostFigures>();
      api.preview.mockReturnValue(answer);
      api.submit.mockReturnValue(of(submittedCostSheet()));
      await type('Profit (%)', '12');

      await press('Submit for approval');
      await workedOut();
      expect(api.submit).not.toHaveBeenCalled();

      answer.next(costFigures({ profitPercent: 12, stamp: 'stamp-3' }));
      await vi.waitFor(() => expect(api.submit).toHaveBeenCalledExactlyOnceWith(9, expect.objectContaining({ profitPercent: 12, stamp: 'stamp-3' })));
    });

    it('leads to what is still missing', async () => {
      await open(costSheetDetail({ figures: newFigures() }));

      await press('Submit for approval');

      await vi.waitFor(() => expect(wordsOf(document.activeElement as HTMLElement)).toBe('Before it can be submitted Enter the profit percentage, or 0 for none.'));
      expect(api.submit).not.toHaveBeenCalled();
    });

    it('leads to the box that is wrong', async () => {
      await open();
      await type('Profit (%)', 'ten');

      await press('Submit for approval');

      await vi.waitFor(() => expect(document.activeElement).toBe(field('Profit (%)')));
      expect(wordsUnder(field('Profit (%)'))).toBe('Enter a percentage from 0 to 1000, such as 7.5.');
      expect(api.preview).not.toHaveBeenCalled();
      expect(api.submit).not.toHaveBeenCalled();
    });

    it('shows the new costs when the comparison says something else meanwhile, and submits nothing', async () => {
      await open();
      api.submit.mockReturnValue(refusal(409, 'cost_sheet.costs_changed', 'A cost has changed since you looked. Look at the figures again.'));
      api.preview.mockReturnValue(of(costFigures({ total: 3000, stamp: 'stamp-7' })));

      await press('Submit for approval');
      await vi.waitFor(() => expect(sums()).toContain('3,000.00'));

      expect(alerts()[0]).toContain('A cost has changed since you looked.');
      expect(footer()).toEqual(['Submit for approval', 'Cancel', 'Save']);

      api.submit.mockReturnValue(of(submittedCostSheet()));
      await press('Submit for approval');
      await vi.waitFor(() => expect(api.submit).toHaveBeenLastCalledWith(9, expect.objectContaining({ stamp: 'stamp-7' })));
    });

    it('says that nobody was chosen who approves', async () => {
      await open();
      api.submit.mockReturnValue(refusal(422, 'cost_sheet.no_approver', 'Nobody approves cost sheets yet. Choose the role in Operations, Settings, RFQ Settings.'));

      await press('Submit for approval');

      await vi.waitFor(() => expect(alerts()).toEqual(['Nobody approves cost sheets yet. Choose the role in Operations, Settings, RFQ Settings.']));
      expect(footer()).toEqual(['Submit for approval', 'Cancel', 'Save']);
    });

    it('shows what somebody else has done to it when nothing would be lost by that', async () => {
      await open();
      api.submit.mockReturnValue(refusal(409, 'cost_sheet.not_changeable', 'CS-26-00001 is waiting for approval already.'));
      api.get.mockReturnValue(of(submittedCostSheet()));

      await press('Submit for approval');
      await vi.waitFor(() => expect(footer()).toEqual(['Change again', 'Close']));

      expect(alerts().join(' ')).toContain('CS-26-00001 is waiting for approval already.');
    });

    it('keeps what was entered when somebody else has changed it, and says so', async () => {
      await open();
      api.submit.mockReturnValue(refusal(409, 'conflict.stale_record', 'The record was changed.'));
      await type('Remarks', 'For the shutdown');

      await press('Submit for approval');
      await vi.waitFor(() => expect(alerts()[0]).toContain('your changes were not saved'));

      expect(api.get).not.toHaveBeenCalled();
      expect(field('Remarks').value).toBe('For the shutdown');
    });
  });

  describe('approving', () => {
    const waiting = (overrides: Partial<CostSheetDetail> = {}) => submittedCostSheet({ canApprove: true, ...overrides });

    it('is offered to whoever the server says may do it, with what was pointed out', async () => {
      allowed = (code) => code === OPERATIONS_PERMISSIONS.costSheet.view;
      await open(waiting({ figures: costFigures({ stamp: '', notes: [costNote('not_lowest', 'The lowest price is not selected for item 1. The reason stands there.')] }) }), 'view');

      expect(footer()).toEqual(['Return', 'Approve', 'Close']);
      expect(alerts()[1]).toBe('Pointed out when it was submitted The lowest price is not selected for item 1. The reason stands there.');
      await expectNoAxeViolations(dialog());
    });

    it('is not offered to anybody else, nor on one that is deleted or decided', async () => {
      await open(submittedCostSheet(), 'view');
      expect(footer()).toEqual(['Change again', 'Close']);
      TestBed.inject(ModalService).closeAll();
      await vi.waitFor(() => expect(dialog()).toBeNull());

      await open(waiting({ isDeleted: true }), 'view');
      expect(footer()).toEqual(['Close']);
    });

    it('approves the version the person has looked at, and says who approved it', async () => {
      const { saved } = await open(waiting(), 'view');
      api.approve.mockReturnValue(of(approvedCostSheet()));

      await press('Approve');
      await vi.waitFor(() => expect(alerts()[0]).toMatch(/^Approved by Grace Hopper on 23 Dec 2026, \d\d:\d\d\.$/));

      expect(api.approve).toHaveBeenCalledExactlyOnceWith(9, 42);
      expect(wordsOf(dialog())).toMatch(/Submitted 23 Dec 2026, \d\d:\d\d, by Ada Lovelace/);
      expect(saved).toHaveBeenCalledExactlyOnceWith(expect.objectContaining({ status: 'approved' }));
      expect(toasts()).toContain('CS-26-00001 is approved.');
      expect(footer()).toEqual(['Change again', 'Close']);
    });

    it('returns it with the reason, and with nothing when the person thought better of it', async () => {
      await open(waiting(), 'view');
      askReason.mockResolvedValueOnce(null);
      await press('Return');
      expect(api.sendBack).not.toHaveBeenCalled();

      askReason.mockResolvedValueOnce('  Ask Sample Trading for a better price first. ');
      api.sendBack.mockReturnValue(of(returnedCostSheet()));
      await press('Return');
      await vi.waitFor(() => expect(alerts()[0]).toContain('Returned by Grace Hopper on 23 Dec 2026'));

      expect(askReason).toHaveBeenLastCalledWith(expect.objectContaining({ title: 'Return CS-26-00001?', label: 'Why is it going back?', confirmLabel: 'Return', maxLength: 500 }));
      expect(api.sendBack).toHaveBeenCalledExactlyOnceWith(9, 42, 'Ask Sample Trading for a better price first.');
      expect(toasts()).toContain('CS-26-00001 is returned.');
      expect(footer()).toEqual(['Edit', 'Close']);
    });

    it('says why it was refused, and shows the sheet as it is now', async () => {
      await open(waiting(), 'view');
      api.approve.mockReturnValue(refusal(409, 'cost_sheet.not_waiting_for_approval', 'CS-26-00001 is approved already.'));
      api.get.mockReturnValue(of(approvedCostSheet()));

      await press('Approve');
      await vi.waitFor(() => expect(footer()).toEqual(['Change again', 'Close']));

      expect(alerts()[0]).toBe('CS-26-00001 is approved already.');
      expect(alerts()[1]).toContain('Approved by Grace Hopper');
    });
  });

  describe('a returned one', () => {
    it('can be changed and submitted again, and says who sent it back and why', async () => {
      await open(returnedCostSheet());

      expect(alerts()[0]).toMatch(/^Returned by Grace Hopper on 23 Dec 2026, \d\d:\d\d: Ask Sample Trading for a better price first\.$/);
      expect(footer()).toEqual(['Submit for approval', 'Cancel', 'Save']);
    });
  });

  describe('taking one back', () => {
    it('makes it a draft after a yes, which can be changed where it is', async () => {
      const { saved } = await open(approvedCostSheet());
      api.changeAgain.mockReturnValue(of(costSheetDetail({ version: 45 })));

      await press('Change again');
      await vi.waitFor(() => expect(footer()).toEqual(['Submit for approval', 'Cancel', 'Save']));

      expect(ask).toHaveBeenCalledExactlyOnceWith(expect.objectContaining({ title: 'Change CS-26-00001 again?', message: expect.stringMatching(/^It is approved\. .* approved again\.$/) }));
      expect(api.changeAgain).toHaveBeenCalledExactlyOnceWith(9, 44);
      expect(saved).toHaveBeenCalledExactlyOnceWith(expect.objectContaining({ status: 'draft' }));
      expect(toasts()).toContain('CS-26-00001 is a draft again.');
      expect(field('Amount', charge(1)).value).toBe('243');
      expect(alerts()).toEqual([]);
    });

    it('opens one that was only looked at for changing', async () => {
      const { closed } = await open(submittedCostSheet(), 'view');
      api.changeAgain.mockReturnValue(of(costSheetDetail({ version: 45 })));

      await press('Change again');

      await vi.waitFor(() => expect(closed).toHaveBeenCalledOnce());
      expect(ask).toHaveBeenCalledExactlyOnceWith(expect.objectContaining({ message: expect.stringMatching(/^It is waiting for approval\./) }));
    });

    it('is not done without a yes, and says why it could not be', async () => {
      await open(approvedCostSheet());
      ask.mockResolvedValueOnce(false);
      await press('Change again');
      expect(api.changeAgain).not.toHaveBeenCalled();

      api.changeAgain.mockReturnValue(refusal(503, 'service.unavailable', 'The service is not available.'));
      await press('Change again');
      await vi.waitFor(() => expect(alerts()).toContain('The service is not available.'));
      expect(footer()).toEqual(['Change again', 'Close']);
    });
  });

  describe('going on to the proposal', () => {
    const PREPARE = 'Prepare proposal';
    const canPrepare = () => [...dialog().querySelectorAll('button')].some((button) => textOf(button) === PREPARE);
    const withProposal = (status: string) => [...costChain('approved'), { kind: 'proposal' as const, id: 3, number: 'PRP-26-00001', status }];

    it('makes the proposal of the RFQ from an approved cost sheet, or says why there can be none', async () => {
      prepare.mockResolvedValueOnce('RFQ-26-00001 has PRP-26-00009 already.');
      await open(approvedCostSheet(), 'view');

      await press(PREPARE);

      expect(prepare).toHaveBeenCalledExactlyOnceWith(7);
      await vi.waitFor(() => expect(alerts()).toContain('RFQ-26-00001 has PRP-26-00009 already.'));
    });

    it('is not offered on one that waits, or when there is a proposal already', async () => {
      await open(submittedCostSheet(), 'view');
      expect(canPrepare()).toBe(false);
      TestBed.inject(ModalService).closeAll();
      await vi.waitFor(() => expect(dialog()).toBeNull());

      await open(approvedCostSheet({ chain: withProposal('draft') }), 'view');
      expect(canPrepare()).toBe(false);
      expect(footer()).toContain('Change again');
    });

    it('cannot be taken back once the customer has its prices', async () => {
      await open(approvedCostSheet({ chain: withProposal('sent') }));

      expect(footer()).toEqual(['Close']);
      expect(alerts().join()).toContain('Start a new revision of the proposal to change it.');
    });
  });

  describe('its versions', () => {
    const versions = [
      { number: 1, settledAt: null, settledByName: null },
      { number: 0, settledAt: '2026-12-23T08:15:00+00:00', settledByName: 'Grace Hopper' },
    ];

    it('leaves the one before to be looked at, and nothing else', async () => {
      api.get.mockReturnValue(of(approvedCostSheet({ latestRevision: 1, versions })));
      await open(costSheetDetail({ revision: 1, latestRevision: 1, versions }));

      (dialog().querySelector('erp-version-choice button') as HTMLElement).click();
      await vi.waitFor(() => expect(document.querySelectorAll('[role="option"]')).toHaveLength(2));
      (document.querySelectorAll('[role="option"]')[1] as HTMLElement).click();
      await settle();

      expect(api.get).toHaveBeenCalledExactlyOnceWith(9, 0);
      expect(alerts().join()).toContain('There is a later version, so this one is only kept to be looked at.');
      expect(footer()).toEqual(['Close']);
    });

    it('is locked once the proposal has ended', async () => {
      await open(approvedCostSheet({ status: 'finalised' }));

      expect(footer()).toEqual(['Close']);
      expect(alerts().join()).toContain('locked');
    });
  });

  describe('when it cannot be changed', () => {
    it('says that the person may only look', async () => {
      allowed = (code) => code === OPERATIONS_PERMISSIONS.costSheet.view;
      await open();

      expect(alerts()[0]).toBe('You can look at this cost sheet. You may not change it.');
      expect(dialog().querySelector('input')).toBeNull();
      expect(footer()).toEqual(['Close']);
    });

    it('says that a deleted one stays as it is', async () => {
      await open(costSheetDetail({ isDeleted: true, chain: [] }));

      expect(alerts()[0]).toBe('This cost sheet is deleted, so it cannot be changed.');
      expect(footer()).toEqual(['Close']);
      expect(wordsOf(dialog())).toContain('Status Deleted');
    });
  });
});
