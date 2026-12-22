import { TestBed } from '@angular/core/testing';
import { afterEach } from 'vitest';
import { expectNoAxeViolations } from '../../../../testing/axe';
import { textOf } from '../../../../testing/dom';
import { quotationLine, quotationVersion } from '../../../../testing/quotation';
import { QuotationAsked } from './quotation-asked';
import type { QuotationVersion } from './quotation-models';

describe('QuotationAsked', () => {
  function render(version: QuotationVersion): HTMLElement {
    const fixture = TestBed.createComponent(QuotationAsked);
    fixture.componentRef.setInput('version', version);
    document.body.append(fixture.nativeElement);
    fixture.detectChanges();
    return fixture.nativeElement as HTMLElement;
  }

  afterEach(() => {
    document.body.innerHTML = '';
  });

  it('says what the original asked: the message as it was written, and the terms', () => {
    const element = render(quotationVersion(0, { replyBy: '2027-01-12', deliveryTerms: 'FCA', body: 'Dear Sir or Madam,\nPlease quote.' }));

    expect(textOf(element)).toContain('Request for quotation RFQ-26-00001');
    expect(textOf(element)).toContain('12 Jan 2027');
    expect(textOf(element)).toContain('FCA');
    expect(element.querySelector('.message')?.textContent).toBe('Dear Sir or Madam,\nPlease quote.');
    expect(textOf(element)).not.toContain('Asked differently');
  });

  it('says what a revision asks differently: the terms, the items, and what is no longer asked for', () => {
    const element = render(
      quotationVersion(2, {
        askedDifferently: ['Delivery terms were EXW'],
        lines: [quotationLine(1, { changes: ['Quantity was 4', 'Unit was SET'] }), quotationLine(3)],
        leftOut: [2, 5],
      }),
    );

    expect(textOf(element)).toContain('Asked differently from Revision 1');
    expect([...element.querySelectorAll('li')].map((point) => textOf(point))).toEqual(['Delivery terms were EXW', 'Item 1: Quantity was 4; Unit was SET', 'No longer asked for: items 2 and 5']);
  });

  it('says that there is no message, for a supplier that was not written to and for a revision without a note', () => {
    expect(textOf(render(quotationVersion(0, { body: null, subject: null })))).toContain('No message went to this supplier from here.');
    expect(textOf(render(quotationVersion(1, { body: null, subject: null })))).toContain('There is no message with this version.');
  });

  it('has nothing an accessibility check can fault', async () => {
    await expectNoAxeViolations(render(quotationVersion(1, { askedDifferently: ['Delivery terms were EXW'], leftOut: [2] })));
  });
});
