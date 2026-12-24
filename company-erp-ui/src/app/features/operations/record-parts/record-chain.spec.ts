import { TestBed } from '@angular/core/testing';
import { provideRouter } from '@angular/router';
import { expectNoAxeViolations } from '../../../../testing/axe';
import { costChain } from '../../../../testing/cost-sheet';
import { wordsOf } from '../../../../testing/dom';
import { RecordChain, stepOf, type RecordKind, type RecordStep } from './record-chain';

describe('RecordChain', () => {
  function create(steps: readonly RecordStep[] | null | undefined, current: { readonly kind: RecordKind; readonly id: number }, linked = true) {
    TestBed.configureTestingModule({ providers: [provideRouter([])] });
    const fixture = TestBed.createComponent(RecordChain);
    fixture.componentRef.setInput('steps', steps);
    fixture.componentRef.setInput('current', current);
    fixture.componentRef.setInput('linked', linked);
    fixture.detectChanges();
    const element = fixture.nativeElement as HTMLElement;
    return { element, steps: () => [...element.querySelectorAll('li')] };
  }

  it('says from the RFQ on what was made, with where each stands, and leads to the others', async () => {
    const { element, steps } = create(costChain('submitted'), { kind: 'price_comparison', id: 5 });

    expect(steps().map((step) => wordsOf(step))).toEqual(['RFQ RFQ-26-00001 Approved', 'Price comparison PC-26-00001 Completed', 'Cost sheet CS-26-00001 Waiting for approval']);
    expect(steps().map((step) => step.querySelector('a')?.getAttribute('href'))).toEqual(['/operations/rfqs?view=7', undefined, '/operations/cost-sheets?view=9']);
    expect(steps().map((step) => step.getAttribute('aria-current'))).toEqual([null, 'step', null]);
    expect(element.querySelector('ol')?.getAttribute('aria-label')).toBe('From the RFQ on');
    await expectNoAxeViolations(element);
  });

  it('leads nowhere while something would be lost by leaving', () => {
    const { element, steps } = create(costChain(), { kind: 'cost_sheet', id: 9 }, false);

    expect(element.querySelector('a')).toBeNull();
    expect(wordsOf(steps()[0])).toContain('RFQ-26-00001');
  });

  it('is not there while there is nothing to tell, and passes over a record it does not know', () => {
    for (const none of [null, undefined, []]) {
      const { element, steps } = create(none, { kind: 'rfq', id: 7 });
      expect(steps()).toEqual([]);
      expect(element.style.display).toBe('none');
      TestBed.resetTestingModule();
    }

    const later = [...costChain(), { kind: 'purchase_order', id: 3, number: 'PO-26-00001', status: 'draft' } as unknown as RecordStep];
    expect(create(later, { kind: 'rfq', id: 7 }).steps()).toHaveLength(3);
  });

  it('ends with the proposal to the customer', () => {
    const { steps } = create([...costChain('approved'), { kind: 'proposal', id: 3, number: 'PRP-26-00001', status: 'sent' }], { kind: 'cost_sheet', id: 9 });

    expect(wordsOf(steps()[3])).toBe('Proposal PRP-26-00001 Sent');
    expect(steps()[3].querySelector('a')?.getAttribute('href')).toBe('/operations/proposals?view=3');
  });

  it('knows which of them are there', () => {
    expect(stepOf(costChain(), 'price_comparison')?.number).toBe('PC-26-00001');
    expect(stepOf(costChain().slice(0, 1), 'cost_sheet')).toBeNull();
    expect(stepOf(undefined, 'rfq')).toBeNull();
  });
});
