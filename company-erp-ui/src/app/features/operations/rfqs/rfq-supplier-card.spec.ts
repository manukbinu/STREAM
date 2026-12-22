import { Component, signal } from '@angular/core';
import { TestBed } from '@angular/core/testing';
import { FormArray, FormControl, FormGroup } from '@angular/forms';
import { provideRouter } from '@angular/router';
import { ModalRef, PERMISSION_CHECKER } from '@erp/ui';
import { afterEach, vi } from 'vitest';
import { expectNoAxeViolations } from '../../../../testing/axe';
import { buttonByName, textOf } from '../../../../testing/dom';
import { CAME_BACK, enquiryLine, enquirySupplier } from '../../../../testing/rfq';
import type { EnquirySupplierPlan } from './rfq-enquiry-models';
import { RfqSupplierCard, type CardFailure, type SupplierGroup } from './rfq-supplier-card';

function groupFor(supplier: EnquirySupplierPlan, own = supplier.hasOwnText): SupplierGroup {
  return new FormGroup({
    own: new FormControl(own, { nonNullable: true }),
    subject: new FormControl(supplier.subject, { nonNullable: true }),
    body: new FormControl(supplier.body, { nonNullable: true }),
    lines: new FormArray(supplier.lines.map((line) => new FormControl(line.included, { nonNullable: true }))),
  });
}

@Component({
  imports: [RfqSupplierCard],
  template: `
    <erp-rfq-supplier-card
      [supplier]="supplier()"
      [group]="group()"
      [editable]="editable()"
      [asked]="asked()"
      [busy]="busy()"
      [working]="working()"
      [mailReady]="mailReady()"
      [failure]="failure()"
      (preview)="previews.push($event)"
      (send)="sends = sends + 1"
    />
  `,
})
class Host {
  readonly supplier = signal<EnquirySupplierPlan>(enquirySupplier(3));
  readonly group = signal<SupplierGroup>(groupFor(enquirySupplier(3)));
  readonly editable = signal(true);
  readonly asked = signal(2);
  readonly busy = signal(false);
  readonly working = signal<'preview' | 'send' | null>(null);
  readonly mailReady = signal(true);
  readonly failure = signal<CardFailure | null>(null);
  readonly previews: ('xlsx' | 'pdf')[] = [];
  sends = 0;
}

describe('RfqSupplierCard', () => {
  async function settle() {
    for (let round = 0; round < 8; round++) {
      TestBed.tick();
      await Promise.resolve();
    }
  }

  async function render(supplier: EnquirySupplierPlan = enquirySupplier(3), setup: (host: Host) => void = () => undefined, can: (code: string) => boolean = () => true) {
    /** Something in the window the card is in is not saved. */
    const dirty = signal(false);
    TestBed.configureTestingModule({
      providers: [provideRouter([]), { provide: PERMISSION_CHECKER, useValue: { can } }, { provide: ModalRef, useValue: { dirty: dirty.asReadonly() } }],
    });
    const fixture = TestBed.createComponent(Host);
    document.body.append(fixture.nativeElement);
    const host = fixture.componentInstance;
    host.supplier.set(supplier);
    host.group.set(groupFor(supplier));
    host.asked.set(supplier.lines.filter((line) => line.included).length);
    setup(host);
    fixture.detectChanges();
    await settle();
    return { fixture, host, dirty, element: fixture.nativeElement as HTMLElement };
  }

  afterEach(async () => {
    document.dispatchEvent(new KeyboardEvent('keydown', { key: 'Escape', bubbles: true }));
    await settle();
    document.body.innerHTML = '';
  });

  /** The boxes of the lines: the switch of the words is a box too, and is not one of them. */
  const checkboxes = (element: HTMLElement) => [...element.querySelectorAll<HTMLInputElement>('input[type="checkbox"]:not([role="switch"])')];

  describe('what it says of the supplier', () => {
    it('is named by the supplier\'s ID and name, with where its enquiry stands', async () => {
      const { element } = await render();

      expect(textOf(element.querySelector('.title') as HTMLElement)).toBe('SED-S003 · Example Supplies LLC');
      expect(textOf(element)).toContain('Not sent yet');
    });

    it.each([
      ['not_planned', 'Not saved yet'],
      ['not_sent', 'Not sent yet'],
      ['sending', 'Sending'],
      ['sent', 'Sent'],
      ['failed', 'Failed'],
      ['undelivered', 'Could not be delivered'],
    ] as const)('says %s as "%s"', async (status, words) => {
      const { element } = await render(enquirySupplier(3, { status }));

      expect(textOf(element.querySelector('erp-status-badge') as HTMLElement)).toBe(words);
    });

    it('says when it was sent and by whom', async () => {
      const { element } = await render(enquirySupplier(3, { status: 'sent', sentAt: '2026-12-12T09:41:00+00:00', sentByName: 'Ada Lovelace', canBeSent: false }));

      expect(textOf(element)).toMatch(/Sent on 12 Dec 2026, \d\d:\d\d by Ada Lovelace\./);
    });

    it('says why it cannot be sent, in the server\'s words', async () => {
      const { element } = await render(enquirySupplier(3, { canBeSent: false, cannotBeSentBecause: 'This supplier has no email address on record.' }));

      expect(textOf(element)).toContain('This supplier has no email address on record.');
      expect(buttonByName(element, 'Send to supplier SED-S003 · Example Supplies LLC').getAttribute('aria-disabled') ?? String(buttonByName(element, 'Send to supplier SED-S003 · Example Supplies LLC').disabled)).toBe('true');
    });

    it('says what the last try did not manage, and how many times it was tried, and offers to send again', async () => {
      const { element } = await render(enquirySupplier(3, { status: 'failed', attempts: 2, lastError: 'The email could not be sent. The mailbox is full.' }));

      expect(textOf(element)).toContain('The last try did not go through');
      expect(textOf(element)).toContain('The mailbox is full.');
      expect(textOf(element)).toContain('Tried 2 times.');
      expect(textOf(buttonByName(element, 'Send again to supplier SED-S003 · Example Supplies LLC'))).toBe('Send again');
    });

    it('says of one that is on its way that it can be sent again later, which does not send it twice, and keeps it as it is', async () => {
      const { element, host, fixture } = await render(enquirySupplier(3, { status: 'sending', attempts: 1 }));

      expect(textOf(element)).toContain('It is on its way. If it still is in a few minutes, send it again: one that has gone does not go twice.');
      expect(buttonByName(element, 'Send again to supplier SED-S003 · Example Supplies LLC').disabled).toBe(false);
      expect(checkboxes(element).every((box) => box.getAttribute('aria-readonly') === 'true' || box.disabled)).toBe(true);

      // What the person has just been told says as much.
      host.failure.set({ text: 'It is not known whether the email has gone.' });
      fixture.detectChanges();
      expect(textOf(element)).not.toContain('If it still is in a few minutes');
    });

    it('does not repeat an old failure once the enquiry has gone', async () => {
      const { element } = await render(enquirySupplier(3, { status: 'sent', lastError: 'An old failure.', canBeSent: false, sentAt: '2026-12-12T09:41:00+00:00' }));

      expect(textOf(element)).not.toContain('An old failure.');
    });

    it('names where the customer is named, and what the person can do about it', async () => {
      const { element } = await render(
        enquirySupplier(3, {
          warnings: [
            { code: 'customer_named', where: 'The subject', message: 'The subject names the customer.' },
            { code: 'customer_named', where: 'Line 2, description', message: 'Line 2, description names the customer.' },
          ],
        }),
      );

      expect(textOf(element)).toContain('This enquiry names the customer');
      expect(textOf(element)).toContain('The subject names the customer.');
      expect(textOf(element)).toContain('Line 2, description names the customer.');
      expect(textOf(element)).toContain('You can change the words, or confirm when you send it.');
    });

    it('says what it was refused with', async () => {
      const { element } = await render(enquirySupplier(3), (host) => host.failure.set({ text: 'This enquiry has been sent.' }));

      expect(textOf(element)).toContain('This enquiry has been sent.');
      expect(element.querySelector('a')).toBeNull();
    });

    it('says that it came back and why, keeps it as it was sent, and offers to send it again', async () => {
      const { element } = await render(
        enquirySupplier(3, { status: 'undelivered', attempts: 1, sentAt: '2026-12-12T09:41:00+00:00', sentByName: 'Ada Lovelace', lastError: CAME_BACK }),
      );

      expect(textOf(element)).toContain('Sent on 12 Dec 2026');
      expect([...element.querySelectorAll('erp-alert')].map((alert) => textOf(alert))).toEqual([`Could not be delivered ${CAME_BACK}`]);
      expect(checkboxes(element).every((box) => box.getAttribute('aria-readonly') === 'true' || box.disabled)).toBe(true);
      expect(buttonByName(element, 'Send again to supplier SED-S003 · Example Supplies LLC').disabled).toBe(false);
    });
  });

  describe('the quotation of the supplier', () => {
    const answered = enquirySupplier(3, { status: 'sent', canBeSent: false, quotation: { id: 12, number: 'SQ-26-00001', latestRevision: 1, status: 'new' } });

    it('is not spoken of until there is one', async () => {
      const { element } = await render();

      expect(textOf(element)).not.toContain('Quotation');
    });

    it('is named with its latest version and where it stands, and opens over the list of quotations', async () => {
      const { element } = await render(answered);

      expect(textOf(element)).toContain('Quotation SQ-26-00001 (Revision 1) New');
      expect(element.querySelector('a')?.getAttribute('href')).toBe('/operations/supplier-quotations?view=12');
    });

    it('is only named for a person who may not see quotations', async () => {
      const { element } = await render(answered, () => undefined, () => false);

      expect(textOf(element)).toContain('Quotation SQ-26-00001 (Revision 1) New');
      expect(element.querySelector('a')).toBeNull();
    });

    it('is only named while something in the window is not saved, which the link would lose, or while something is being done', async () => {
      const { element, dirty, host, fixture } = await render(answered);

      dirty.set(true);
      fixture.detectChanges();
      expect(element.querySelector('a')).toBeNull();
      expect(textOf(element)).toContain('Quotation SQ-26-00001 (Revision 1) New');

      dirty.set(false);
      fixture.detectChanges();
      expect(element.querySelector('a')).not.toBeNull();

      host.busy.set(true);
      fixture.detectChanges();
      expect(element.querySelector('a')).toBeNull();
    });
  });

  describe('the lines', () => {
    it('are a table with a box for each, that says which supplier and which line, and the item, the words, the quantity and how the supplier was found', async () => {
      const { element } = await render(enquirySupplier(3, { lines: [enquiryLine(1), enquiryLine(2, { basis: 'manufacturer', itemCode: null, unitCode: null, quantity: 3 })] }));

      expect(checkboxes(element).map((box) => box.getAttribute('aria-label'))).toEqual(['Ask supplier SED-S003 · Example Supplies LLC about line 1', 'Ask supplier SED-S003 · Example Supplies LLC about line 2']);
      expect(checkboxes(element).every((box) => box.checked)).toBe(true);
      const rows = [...element.querySelectorAll('tbody tr')].map((row) => textOf(row));
      expect(rows[0]).toContain('SED-I001');
      expect(rows[0]).toContain('Hex bolt M8 x 10');
      expect(rows[0]).toContain('12.5 PCS');
      expect(rows[0]).toContain('Item');
      expect(rows[1]).toContain('No item yet');
      expect(rows[1]).toContain('3');
      expect(rows[1]).toContain('Manufacturer');
    });

    it('have a column of the certificates they ask for, only when some line asks for one', async () => {
      const without = await render(enquirySupplier(3, { lines: [enquiryLine(1)] }));
      const headings = (element: HTMLElement) => [...element.querySelectorAll('thead th')].map((heading) => textOf(heading));
      expect(headings(without.element)).not.toContain('Certificates');
      TestBed.resetTestingModule();
      document.body.innerHTML = '';

      const { element } = await render(enquirySupplier(3, { lines: [enquiryLine(1, { certificateCodes: ['CE', 'ISO-9001'] }), enquiryLine(2)] }));
      expect(headings(element)).toContain('Certificates');
      const rows = [...element.querySelectorAll('tbody tr')].map((row) => textOf(row));
      expect(rows[0]).toContain('CE, ISO-9001');
      expect(rows[1]).toContain('No certificates');
    });

    it('say that a supplier is the item\'s own manufacturer, in words, for a line it is asked directly about', async () => {
      const { element } = await render(enquirySupplier(3, { lines: [enquiryLine(1, { basis: 'manufacturer_self' }), enquiryLine(2, { basis: 'item' })] }));

      const rows = [...element.querySelectorAll('tbody tr')].map((row) => textOf(row));
      expect(rows[0]).toContain("The item's manufacturer");
      expect(rows[1]).not.toContain("The item's manufacturer");
      const badge = [...element.querySelectorAll('erp-status-badge')].find((each) => textOf(each) === "The item's manufacturer");
      expect(badge).toBeDefined();
    });

    it('leave a line out when its box is cleared, and say so in what the person decided', async () => {
      const { element, host } = await render();

      checkboxes(element)[1].click();
      await settle();

      expect(host.group().controls.lines.value).toEqual([true, false]);
    });

    it('show a line that was left out as not ticked', async () => {
      const { element } = await render(enquirySupplier(3, { lines: [enquiryLine(1), enquiryLine(2, { included: false })] }));

      expect(checkboxes(element).map((box) => box.checked)).toEqual([true, false]);
    });

    it('cannot be changed once the enquiry has gone, or by a person who may not change the plan', async () => {
      const gone = await render(enquirySupplier(3, { status: 'sent', canBeSent: false }));
      expect(checkboxes(gone.element).every((box) => box.getAttribute('aria-readonly') === 'true' || box.disabled || box.readOnly)).toBe(true);
      checkboxes(gone.element)[0].click();
      await settle();
      expect(gone.host.group().controls.lines.value).toEqual([true, true]);
      gone.fixture.destroy();
      document.body.innerHTML = '';
      TestBed.resetTestingModule();

      const looking = await render(enquirySupplier(3), (host) => host.editable.set(false));
      expect(checkboxes(looking.element).every((box) => box.getAttribute('aria-readonly') === 'true' || box.disabled || box.readOnly)).toBe(true);
    });
  });

  describe('the words', () => {
    it('are the ones every supplier is told, until the person gives this supplier its own', async () => {
      const { element } = await render();

      expect(textOf(element)).toContain('Own message');
      expect(textOf(element)).toContain('This supplier is told what every supplier is told');
      expect(element.querySelector('erp-text-input')).toBeNull();
      expect(element.querySelector('erp-textarea')).toBeNull();
    });

    it('can be its own: the subject and the message appear when the switch is turned on', async () => {
      const { element, host } = await render();

      (element.querySelector('erp-switch button, erp-switch input') as HTMLElement).click();
      await settle();

      expect(host.group().controls.own.value).toBe(true);
      expect(element.querySelector('erp-text-input')).not.toBeNull();
      expect(element.querySelector('erp-textarea')).not.toBeNull();
      expect(textOf(element)).toContain('This supplier is told its own words');
    });

    it('show the supplier\'s own words when it has them', async () => {
      const own = enquirySupplier(3, { hasOwnText: true, subject: 'Our enquiry RFQ-26-00001 for you', body: 'Dear colleague, please quote.' });
      const { element } = await render(own);

      expect((element.querySelector('erp-text-input input') as HTMLInputElement).value).toBe('Our enquiry RFQ-26-00001 for you');
      expect((element.querySelector('erp-textarea textarea') as HTMLTextAreaElement).value).toBe('Dear colleague, please quote.');
    });
  });

  describe('the sheet and Send', () => {
    const openPreview = async (element: HTMLElement) => {
      buttonByName(element, 'Preview the sheet of SED-S003 · Example Supplies LLC').click();
      await settle();
    };
    const choose = async (name: string) => {
      ([...document.querySelectorAll<HTMLButtonElement>('.cdk-overlay-container [role="menuitem"]')].find((item) => textOf(item).startsWith(name)) as HTMLButtonElement).click();
      await settle();
    };

    it('offers the sheet as Excel and as PDF, and says which the person chose', async () => {
      const { element, host } = await render();

      await openPreview(element);
      expect([...document.querySelectorAll('.cdk-overlay-container [role="menuitem"]')].map((item) => textOf(item))).toEqual(['Excel (.xlsx)', 'PDF']);
      await choose('PDF');
      await openPreview(element);
      await choose('Excel');

      expect(host.previews).toEqual(['pdf', 'xlsx']);
    });

    it('says the sheet is being made while it is', async () => {
      const { element } = await render(enquirySupplier(3), (host) => host.working.set('preview'));

      expect(textOf(element)).toContain('Making the sheet…');
    });

    it('cannot make the sheet of an enquiry that is not saved for a person who may not save it', async () => {
      const { element } = await render(enquirySupplier(3, { enquiryId: null, status: 'not_planned' }), (host) => host.editable.set(false));

      await openPreview(element);

      const items = [...document.querySelectorAll<HTMLButtonElement>('.cdk-overlay-container [role="menuitem"]')];
      expect(items.every((item) => item.disabled || item.getAttribute('aria-disabled') === 'true')).toBe(true);
      expect(items.map((item) => textOf(item)).join(' ')).toContain('Not saved yet');
    });

    it('sends when Send is pressed', async () => {
      const { element, host } = await render();

      buttonByName(element, 'Send to supplier SED-S003 · Example Supplies LLC').click();

      expect(host.sends).toBe(1);
    });

    it.each([
      ['a person who may not change the plan', (host: Host) => host.editable.set(false)],
      ['something else being done', (host: Host) => host.busy.set(true)],
      ['mail that cannot be sent', (host: Host) => host.mailReady.set(false)],
      ['no line asked about', (host: Host) => host.asked.set(0)],
    ])('does not send for %s', async (_why, setup) => {
      const { element, host } = await render(enquirySupplier(3), setup);

      buttonByName(element, 'Send to supplier SED-S003 · Example Supplies LLC').click();

      expect(host.sends).toBe(0);
    });

    it('says why Send waits when the person could not otherwise tell', async () => {
      const mail = await render(enquirySupplier(3), (host) => host.mailReady.set(false));
      expect(textOf(mail.element)).toContain('Nothing can be sent yet. Why is said at the top.');
      mail.fixture.destroy();
      document.body.innerHTML = '';
      TestBed.resetTestingModule();

      const none = await render(enquirySupplier(3), (host) => host.asked.set(0));
      expect(textOf(none.element)).toContain('Choose at least one line to ask about.');
    });

    it('is busy while the enquiry goes, and has no Send once it has gone', async () => {
      const going = await render(enquirySupplier(3), (host) => host.working.set('send'));
      expect(buttonByName(going.element, 'Send to supplier SED-S003 · Example Supplies LLC').getAttribute('aria-busy')).toBe('true');
      going.fixture.destroy();
      document.body.innerHTML = '';
      TestBed.resetTestingModule();

      const gone = await render(enquirySupplier(3, { status: 'sent', canBeSent: false }));
      expect([...gone.element.querySelectorAll('button')].some((button) => (button.getAttribute('aria-label') ?? '').startsWith('Send'))).toBe(false);
    });
  });

  describe('for everybody', () => {
    it.each([
      ['not sent yet', enquirySupplier(3), undefined],
      ['with its own words', enquirySupplier(3, { hasOwnText: true, subject: 'Own RFQ-26-00001', body: 'Own words' }), undefined],
      ['sent', enquirySupplier(3, { status: 'sent', canBeSent: false, sentAt: '2026-12-12T09:41:00+00:00', sentByName: 'Ada Lovelace' }), undefined],
      ['failed, with a warning', enquirySupplier(3, { status: 'failed', attempts: 2, lastError: 'It failed.', warnings: [{ code: 'customer_named', where: 'The subject', message: 'The subject names the customer.' }] }), undefined],
      ['refused', enquirySupplier(3), { text: 'The system has no mail service set up.' }],
      ['came back, with a quotation', enquirySupplier(3, { status: 'undelivered', attempts: 1, lastError: CAME_BACK, quotation: { id: 12, number: 'SQ-26-00001', latestRevision: 0, status: 'checked' } }), undefined],
    ] as const)('has nothing an accessibility check can fault: %s', async (_name, supplier, failure) => {
      const { element } = await render(supplier, (host) => host.failure.set(failure ?? null));

      await expectNoAxeViolations(element);
    });

    it('has nothing an accessibility check can fault with its menu open', async () => {
      const { element } = await render();
      buttonByName(element, 'Preview the sheet of SED-S003 · Example Supplies LLC').click();
      await settle();

      await expectNoAxeViolations(document.body);
    });
  });
});

void vi;
