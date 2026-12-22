import { TestBed } from '@angular/core/testing';
import { provideRouter } from '@angular/router';
import { afterEach, vi } from 'vitest';
import { expectNoAxeViolations } from '../../../../testing/axe';
import { textOf } from '../../../../testing/dom';
import { QuotationSending, type SendingRow } from './quotation-sending';

const row = (quotationId: number, state: SendingRow['state'], text: string | null = null): SendingRow => ({
  quotationId,
  quotationNumber: `SQ-26-0000${quotationId}`,
  supplier: `SED-S00${quotationId} · Supplier ${quotationId}`,
  version: 'Revision 1',
  state,
  text,
});

describe('QuotationSending', () => {
  function render(rows: readonly SendingRow[], inputs: Record<string, unknown> = {}) {
    TestBed.configureTestingModule({ providers: [provideRouter([])] });
    const fixture = TestBed.createComponent(QuotationSending);
    for (const [name, value] of Object.entries({ rows, linked: true, ownId: 1, ...inputs })) {
      fixture.componentRef.setInput(name, value);
    }
    const dismissed = vi.fn();
    fixture.componentInstance.dismissed.subscribe(dismissed);
    document.body.append(fixture.nativeElement);
    fixture.detectChanges();
    return { element: fixture.nativeElement as HTMLElement, dismissed };
  }

  afterEach(() => {
    document.body.innerHTML = '';
    TestBed.resetTestingModule();
  });

  /** What each row says, one thing after another. */
  const said = (element: HTMLElement) => [...element.querySelectorAll('li')].map((row) => [...row.children].map((each) => textOf(each)));

  it('says who has it, who is being written to and who waits, while they are being sent', () => {
    const { element } = render([row(1, 'sent'), row(2, 'sending'), row(3, 'waiting')], { running: true });

    expect(textOf(element)).toContain('Sending the revision');
    expect(said(element)).toEqual([
      ['Sent', 'SED-S001 · Supplier 1, Revision 1'],
      ['Sending', 'SED-S002 · Supplier 2, Revision 1'],
      ['Waiting', 'SED-S003 · Supplier 3, Revision 1'],
    ]);
    expect(element.querySelector('button')).toBeNull();
  });

  it('says how many it went to, why the others did not get it, and where theirs waits', () => {
    const { element } = render([row(1, 'failed', 'The mailbox is full.'), row(2, 'sent'), row(3, 'skipped', 'Not tried.')]);

    expect(textOf(element)).toContain('Sent to 1 of 3 suppliers');
    expect(said(element)).toEqual([
      ['Not sent', 'SED-S001 · Supplier 1, Revision 1', 'The mailbox is full.'],
      ['Sent', 'SED-S002 · Supplier 2, Revision 1'],
      ['Not sent', 'SED-S003 · Supplier 3, Revision 1', 'Not tried.', 'It waits in SQ-26-00003.'],
    ]);
    // The first is of the quotation that is open: it needs no way there.
    expect([...element.querySelectorAll('a')].map((link) => link.getAttribute('href'))).toEqual(['/?view=3']);
  });

  it('does not say of one that may have gone that it did not', () => {
    const { element } = render([row(1, 'sent'), row(2, 'unknown', 'The mail service did not answer.')]);

    expect(said(element)[1]).toEqual(['Not known yet', 'SED-S002 · Supplier 2, Revision 1', 'The mail service did not answer.', 'Look again in SQ-26-00002.']);
    expect(textOf(element)).toContain('Sent to 1 of 2 suppliers');
  });

  it('only names the other quotations while something in the window is unsaved', () => {
    const { element } = render([row(2, 'failed', 'It failed.')], { linked: false });

    expect(element.querySelector('a')).toBeNull();
  });

  it.each([
    [[row(1, 'sent')], 'Sent to the supplier'],
    [[row(1, 'sent'), row(2, 'sent')], 'Sent to all 2 suppliers'],
    [[row(1, 'failed')], 'Sent to 0 of 1 supplier'],
  ] as const)('says it in a heading: %#', (rows, heading) => {
    expect(textOf(render(rows).element)).toContain(heading);
  });

  it('can be put away once it is over', () => {
    const { element, dismissed } = render([row(1, 'sent'), row(2, 'failed')]);

    element.querySelector('button')?.click();

    expect(dismissed).toHaveBeenCalledTimes(1);
  });

  it('has nothing an accessibility check can fault', async () => {
    await expectNoAxeViolations(render([row(1, 'sent'), row(2, 'failed', 'It failed.')]).element);
  });
});
