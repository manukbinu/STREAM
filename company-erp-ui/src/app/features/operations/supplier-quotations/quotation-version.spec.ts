import { Component, signal } from '@angular/core';
import { TestBed } from '@angular/core/testing';
import { provideRouter } from '@angular/router';
import { afterEach, vi } from 'vitest';
import { expectNoAxeViolations } from '../../../../testing/axe';
import { buttonByName, textOf } from '../../../../testing/dom';
import { menuEntries } from '../../../../testing/export';
import { quotationDetail, quotationVersion, unknownSupplier, waitingRevision } from '../../../../testing/quotation';
import { CAME_BACK } from '../../../../testing/rfq';
import type { QuotationDetail, QuotationVersion } from './quotation-models';
import { QuotationVersionStanding, versionStanding } from './quotation-version';

@Component({
  imports: [QuotationVersionStanding],
  template: `
    <erp-quotation-version
      [quotation]="quotation()"
      [version]="version()"
      [mayRemove]="mayRemove()"
      [linked]="linked()"
      [busy]="busy()"
      [working]="working()"
      (send)="done.push('send')"
      (remove)="done.push('remove')"
      (sheet)="done.push($event)"
    />
  `,
})
class Host {
  readonly quotation = signal<QuotationDetail>(quotationDetail());
  readonly version = signal<QuotationVersion>(quotationVersion(0));
  readonly mayRemove = signal(true);
  readonly linked = signal(true);
  readonly busy = signal(false);
  readonly working = signal<'send' | 'remove' | 'sheet' | null>(null);
  readonly done: string[] = [];
}

describe('versionStanding', () => {
  it.each([
    [quotationVersion(0), 'Sent on 12 Dec 2026'],
    [quotationVersion(0, { sending: 'recorded' }), 'This supplier was not sent an enquiry from here.'],
    [quotationVersion(1, { sending: 'recorded' }), 'Nothing was sent to the supplier.'],
    [quotationVersion(1, { sending: 'sending' }), 'On its way to the supplier. Look again in a moment.'],
    [quotationVersion(1, { sending: 'sending', canSend: true }), 'which has not said whether it went. Send it again to find out: one that has gone does not go twice.'],
    [waitingRevision(1), 'It has not been sent to the supplier yet.'],
    [waitingRevision(1, { sending: 'failed', attempts: 1 }), 'It could not be sent.'],
    [waitingRevision(1, { sending: 'failed', attempts: 3 }), 'It could not be sent (tried 3 times).'],
    [quotationVersion(1, { sending: 'undelivered' }), ', and it came back.'],
  ])('says where the asking of a version stands: %#', (version, words) => {
    expect(versionStanding(version)).toContain(words);
  });

  it('leaves out who did it where nobody is known', () => {
    expect(versionStanding(quotationVersion(0, { sentByName: null }))).not.toContain(' by ');
  });
});

describe('QuotationVersionStanding', () => {
  async function render(version: QuotationVersion, setup: (host: Host) => void = () => undefined, quotation = quotationDetail({ versions: version.number === 0 ? [version] : [quotationVersion(0), version] })) {
    TestBed.configureTestingModule({ providers: [provideRouter([])] });
    const fixture = TestBed.createComponent(Host);
    document.body.append(fixture.nativeElement);
    const host = fixture.componentInstance;
    host.quotation.set(quotation);
    host.version.set(version);
    setup(host);
    fixture.detectChanges();
    await Promise.resolve();
    fixture.detectChanges();
    return { fixture, host, element: fixture.nativeElement as HTMLElement };
  }

  afterEach(() => {
    document.body.innerHTML = '';
  });

  const names = (element: HTMLElement) => [...element.querySelectorAll('button')].map((button) => button.getAttribute('aria-label') ?? textOf(button));

  it('offers only the sheet for the original, which goes out from the RFQ', async () => {
    const { element } = await render(quotationVersion(0));

    expect(textOf(element)).toContain('Sent on 12 Dec 2026');
    expect(names(element)).toEqual(['The sheet of Original']);
  });

  it('gives the sheet as Excel or as PDF', async () => {
    const { element, host } = await render(quotationVersion(0));

    buttonByName(element, 'The sheet of Original').click();
    await vi.waitFor(() => expect(menuEntries()).toEqual(['Excel (.xlsx)', 'PDF']));
    ([...document.querySelectorAll<HTMLButtonElement>('.cdk-overlay-container [role="menuitem"]')][1]).click();

    expect(host.done).toEqual(['pdf']);
  });

  it('has no sheet while nobody knows which supplier it is from', async () => {
    const quotation = unknownSupplier();
    const { element } = await render(quotation.versions[0], () => undefined, quotation);

    expect(names(element)).toEqual([]);
  });

  it('offers to send a revision that waits, and to take it away', async () => {
    const { element, host } = await render(waitingRevision(1));

    buttonByName(element, 'Send, Revision 1').click();
    buttonByName(element, 'Remove Revision 1').click();

    expect(host.done).toEqual(['send', 'remove']);
  });

  it('says why the last try did not go through, and offers to send it again', async () => {
    const { element } = await render(waitingRevision(1, { sending: 'failed', attempts: 1, lastError: 'The mailbox is full.' }));

    expect(textOf(element)).toContain('The last try did not go through The mailbox is full.');
    expect(names(element)).toContain('Send again, Revision 1');
  });

  it('offers to ask again about one that is on its way only once the answer is not to be waited for any more', async () => {
    const waits = await render(quotationVersion(1, { sending: 'sending' }));
    expect(names(waits.element)).toEqual(['The sheet of Revision 1']);
    waits.fixture.destroy();
    TestBed.resetTestingModule();

    const { element, host } = await render(quotationVersion(1, { sending: 'sending', canSend: true }));
    buttonByName(element, 'Send again, Revision 1').click();
    expect(host.done).toEqual(['send']);
  });

  it('sends a person to the RFQ for an original that came back: enquiries are sent there', async () => {
    const back = quotationVersion(0, { sending: 'undelivered', lastError: CAME_BACK });
    const linked = await render(back);
    expect(textOf(linked.element)).toContain(`Could not be delivered ${CAME_BACK} Send it again from the Suppliers tab of RFQ-26-00001.`);
    expect(linked.element.querySelector('a')?.getAttribute('href')).toBe('/operations/rfqs?view=7');
    linked.fixture.destroy();
    TestBed.resetTestingModule();

    // Without the right to open it, or with something unsaved, it is only named.
    const plain = await render(back, (host) => host.linked.set(false));
    expect(textOf(plain.element)).toContain('from the Suppliers tab of RFQ-26-00001.');
    expect(plain.element.querySelector('a')).toBeNull();
  });

  it('says why a revision cannot be sent now, with Send waiting', async () => {
    const { element, host } = await render(waitingRevision(1, { canSend: false, cannotSendBecause: 'This supplier has no email address on record.' }));

    expect(textOf(element)).toContain('This supplier has no email address on record.');
    buttonByName(element, 'Send, Revision 1').click();
    expect(host.done).toEqual([]);
  });

  it('does not offer to send to a person who may not, nor to take away what may not be', async () => {
    const quotation = quotationDetail({ versions: [quotationVersion(0), waitingRevision(1)], canReviseAndSend: false });
    const { element } = await render(quotation.versions[1], (host) => host.mayRemove.set(false), quotation);

    expect(names(element)).toEqual(['The sheet of Revision 1']);
  });

  it('says where a revision names the customer, before it is sent', async () => {
    const { element } = await render(waitingRevision(1, { warnings: [{ code: 'customer_named', where: 'The subject', message: 'The subject names the customer.' }] }));

    expect(textOf(element)).toContain('Revision 1 names the customer');
    expect([...element.querySelectorAll('li')].map((point) => textOf(point))).toEqual(['The subject names the customer.']);
    expect(textOf(element)).toContain('You are asked to confirm it when you send it.');
  });

  it('can start nothing while something else is being done', async () => {
    const { element, host } = await render(waitingRevision(1), (each) => {
      each.busy.set(true);
      each.working.set('send');
    });

    buttonByName(element, 'Send, Revision 1').click();
    buttonByName(element, 'Remove Revision 1').click();

    expect(host.done).toEqual([]);
    expect(buttonByName(element, 'Send, Revision 1').getAttribute('aria-busy')).toBe('true');
  });

  it.each([
    ['the original', quotationVersion(0)],
    ['a revision that failed and names the customer', waitingRevision(1, { sending: 'failed', lastError: 'It failed.', warnings: [{ code: 'customer_named', where: 'The subject', message: 'The subject names the customer.' }] })],
    ['an original that came back', quotationVersion(0, { sending: 'undelivered', lastError: CAME_BACK })],
    ['a revision that cannot go', waitingRevision(1, { canSend: false, cannotSendBecause: 'This supplier has no email address on record.' })],
  ])('has nothing an accessibility check can fault: %s', async (_name, version) => {
    const { element } = await render(version);

    await expectNoAxeViolations(element);
  });
});
