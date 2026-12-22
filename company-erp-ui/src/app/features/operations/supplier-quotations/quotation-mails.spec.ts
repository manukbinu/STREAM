import { Component, signal } from '@angular/core';
import { TestBed } from '@angular/core/testing';
import { afterEach } from 'vitest';
import { expectNoAxeViolations } from '../../../../testing/axe';
import { buttonByName, textOf } from '../../../../testing/dom';
import { answeredSheet, quotationFile, quotationMail } from '../../../../testing/quotation';
import { QuotationMails } from './quotation-mails';
import type { QuotationMail } from './quotation-models';

@Component({
  imports: [QuotationMails],
  template: `
    <erp-quotation-mails [mails]="mails()" [mayEdit]="mayEdit()" [busy]="busy()" (download)="done.push('download ' + $event.id)" (usePrices)="done.push('use ' + $event.id)" (recordRevision)="done.push('record ' + $event.id)" />
  `,
})
class Host {
  readonly mails = signal<readonly QuotationMail[]>([]);
  readonly mayEdit = signal(true);
  readonly busy = signal(false);
  readonly done: string[] = [];
}

describe('QuotationMails', () => {
  function render(mails: readonly QuotationMail[], setup: (host: Host) => void = () => undefined) {
    const fixture = TestBed.createComponent(Host);
    document.body.append(fixture.nativeElement);
    fixture.componentInstance.mails.set(mails);
    setup(fixture.componentInstance);
    fixture.detectChanges();
    return { fixture, host: fixture.componentInstance, element: fixture.nativeElement as HTMLElement };
  }

  afterEach(() => {
    document.body.innerHTML = '';
  });

  const cards = (element: HTMLElement) => [...element.querySelectorAll<HTMLElement>('erp-card')];

  it('has the newest first, each with its subject, when and by whom, which way it went and the version it belongs to', () => {
    const { element } = render([
      quotationMail(1, { subject: 'RE: first' }),
      quotationMail(2, { subject: 'Revision 1', direction: 'sent', versionNumber: 1, senderName: 'Example Trading', senderAddress: null, at: '2026-12-15T08:00:00+00:00' }),
    ]);

    const [newest, oldest] = cards(element).map((card) => textOf(card));
    expect(newest).toContain('Revision 1');
    expect(newest).toContain('15 Dec 2026');
    expect(newest).toContain(', by Example Trading');
    expect(newest).toContain('Sent');
    expect(oldest).toContain('RE: first');
    expect(oldest).toContain(', from Sam Seller (sam@example-supplies.test)');
    expect(oldest).toContain('Received');
    expect(oldest).toContain('Original');
  });

  it('shows the text as text: what looks like a page stays the characters it is made of', () => {
    const { element } = render([quotationMail(1, { text: '<img src="https://example.test/p.gif"><b>12</b>\nRegards' })]);

    expect(element.querySelector('.text')?.textContent).toBe('<img src="https://example.test/p.gif"><b>12</b>\nRegards');
    expect(element.querySelector('.text img, .text b, .text a')).toBeNull();
  });

  it('says what makes a mail doubtful', () => {
    const { element } = render([quotationMail(1, { senderIsUnknown: true, senderCheckFailed: true })]);

    expect(textOf(element)).toContain('This came from an address you did not write to.');
    expect(textOf(element)).toContain('The sender could not be confirmed');
  });

  it('shows the beginning of a long mail, and the rest when it is asked for', () => {
    const long = `${'word '.repeat(400)}END`;
    const { element, fixture } = render([quotationMail(1, { subject: 'RE: long', text: long })]);
    expect(textOf(element.querySelector('.text') as HTMLElement)).not.toContain('END');

    buttonByName(element, 'Show the whole text of RE: long').click();
    fixture.detectChanges();
    expect(element.querySelector('.text')?.textContent).toBe(long);

    buttonByName(element, 'Show less of RE: long').click();
    fixture.detectChanges();
    expect(textOf(element.querySelector('.text') as HTMLElement)).not.toContain('END');
  });

  it('says what is not there: no text, a text that was cut, files that were not kept', () => {
    const { element } = render([quotationMail(1, { text: '', textIsCut: true, notes: [{ code: 'file_not_kept', message: '"setup.exe" was not kept: this kind of file is not taken.' }] })]);

    expect(textOf(element)).toContain('There is no text in this mail.');
    expect(textOf(element)).toContain('The mail was longer than what is kept.');
    expect(textOf(element)).toContain('"setup.exe" was not kept');
  });

  it('gives its files, and offers the prices of our own sheet that came back filled in', () => {
    const { element, host } = render([quotationMail(1, { files: [quotationFile(11, { fileName: 'offer.pdf' }), answeredSheet(12)] })]);

    buttonByName(element, 'Download offer.pdf').click();
    buttonByName(element, 'Use the prices of sheet-12.xlsx').click();
    buttonByName(element, 'Record the prices of sheet-12.xlsx as a new revision').click();

    expect(host.done).toEqual(['download 11', 'use 12', 'record 12']);
    expect(textOf(element)).toContain('2.0 KB');
  });

  it('offers no prices to a person who may only look, and starts nothing while something is being done', () => {
    const mail = quotationMail(1, { files: [answeredSheet(12)] });
    const looking = render([mail], (host) => host.mayEdit.set(false));
    expect([...looking.element.querySelectorAll('button')].map((button) => button.getAttribute('aria-label'))).toEqual(['Download sheet-12.xlsx']);
    looking.fixture.destroy();

    const busy = render([mail], (host) => host.busy.set(true));
    buttonByName(busy.element, 'Use the prices of sheet-12.xlsx').click();
    expect(busy.host.done).toEqual([]);
  });

  it('says what will be here when there are no mails', () => {
    expect(textOf(render([]).element)).toContain('No mails yet');
  });

  it('has nothing an accessibility check can fault', async () => {
    const { element } = render([
      quotationMail(1, { senderIsUnknown: true, senderCheckFailed: true, text: 'word '.repeat(400), files: [answeredSheet(12)], notes: [{ code: 'x', message: 'A file was not kept.' }] }),
      quotationMail(2, { subject: '', direction: 'sent' }),
    ]);

    await expectNoAxeViolations(element);
  });
});
