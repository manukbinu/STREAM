import { TestBed } from '@angular/core/testing';
import { vi } from 'vitest';
import { expectNoAxeViolations } from '../../../../testing/axe';
import { textOf } from '../../../../testing/dom';
import type { TermsText } from './record-rows';
import { RecordTerms } from './record-terms';

const PAYMENT: TermsText = { id: 8, title: 'Payment', body: 'Within 30 days of the invoice.' };
const DELIVERY: TermsText = { id: 9, title: 'Delivery', body: 'To our yard.' };
const WITHDRAWN: TermsText = { id: 4, title: 'Old warranty', body: 'Six months.' };

describe('RecordTerms', () => {
  function render(chosen: readonly number[] = [], editable = true, held: readonly TermsText[] = []) {
    const fixture = TestBed.createComponent(RecordTerms);
    fixture.componentRef.setInput('offered', [PAYMENT, DELIVERY]);
    fixture.componentRef.setInput('held', held);
    fixture.componentRef.setInput('chosen', chosen);
    fixture.componentRef.setInput('editable', editable);
    fixture.componentRef.setInput('emptyTitle', 'No terms for suppliers yet');
    fixture.componentRef.setInput('emptyDescription', 'Add them under Terms and Conditions.');
    const changed = vi.fn();
    fixture.componentInstance.chosen.subscribe(changed);
    fixture.detectChanges();
    const element = fixture.nativeElement as HTMLElement;
    const box = (title: string) => element.querySelector<HTMLInputElement>(`input[type="checkbox"][aria-label="${title}"]`) as HTMLInputElement;
    return { element, changed, box };
  }

  it('lists the terms on offer with their wording, ticked where the record has them', () => {
    const { element, box } = render([8]);

    for (const text of ['Description', 'Payment', 'Within 30 days of the invoice.', 'Delivery', 'To our yard.']) {
      expect(textOf(element)).toContain(text);
    }
    expect(box('Payment').checked).toBe(true);
    expect(box('Delivery').checked).toBe(false);
    expect(textOf(element)).not.toContain('No longer offered');
  });

  it('keeps terms the record has after they stop being offered, and says so', () => {
    const { element, box } = render([4], true, [WITHDRAWN]);

    expect(textOf(element)).toContain('Old warranty');
    expect(textOf(element)).toContain('No longer offered');
    expect(box('Old warranty').checked).toBe(true);
  });

  it('adds and takes away what is ticked, also before the screen has redrawn', () => {
    const { changed, box } = render([8]);

    box('Delivery').click();
    expect(changed).toHaveBeenLastCalledWith([8, 9]);

    box('Payment').click();
    expect(changed).toHaveBeenLastCalledWith([9]);
  });

  it('cannot be ticked when it is only being looked at', () => {
    const { changed, box } = render([8], false);

    box('Delivery').click();

    expect(box('Delivery').checked).toBe(false);
    expect(changed).not.toHaveBeenCalled();
  });

  it('says where terms are added when there are none', () => {
    const fixture = TestBed.createComponent(RecordTerms);
    fixture.componentRef.setInput('offered', []);
    fixture.componentRef.setInput('chosen', []);
    fixture.componentRef.setInput('emptyTitle', 'No terms for suppliers yet');
    fixture.componentRef.setInput('emptyDescription', 'Add them under Terms and Conditions.');
    fixture.detectChanges();

    expect(textOf(fixture.nativeElement)).toContain('No terms for suppliers yet');
  });

  it('has no accessibility violations', async () => {
    const { element } = render([8], true, [WITHDRAWN]);

    await expectNoAxeViolations(element);
  });
});
