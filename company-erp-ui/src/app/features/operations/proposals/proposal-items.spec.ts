import { TestBed } from '@angular/core/testing';
import { vi } from 'vitest';
import { expectNoAxeViolations } from '../../../../testing/axe';
import { buttonByName, wordsOf } from '../../../../testing/dom';
import { gasketOffer, notQuotedOffer, proposalFigures, unpricedFigures, valveOffer } from '../../../../testing/proposal';
import { ProposalItems } from './proposal-items';
import type { ProposalFigures } from './proposal-models';

describe('ProposalItems', () => {
  function render(figures: ProposalFigures = proposalFigures(), editable = false) {
    const fixture = TestBed.createComponent(ProposalItems);
    fixture.componentRef.setInput('figures', figures);
    fixture.componentRef.setInput('editable', editable);
    fixture.detectChanges();
    const element = fixture.nativeElement as HTMLElement;
    return { fixture, element, rows: () => [...element.querySelectorAll('tbody tr')].map((row) => wordsOf(row)), sums: () => [...element.querySelectorAll('tfoot tr')].map((row) => wordsOf(row)) };
  }

  it('shows what the customer reads of each item, and what it all comes to with the VAT', async () => {
    const { element, rows, sums } = render();

    expect(rows()[0]).toContain('Customer line 10 · Material 700123');
    expect(rows()[0]).toContain('Flexa FG-4 14 days 10 EA 15.73 157.30');
    expect(sums()).toEqual(['Total without VAT USD 2,940.30', 'VAT 5% 147.02', 'Total USD 3,087.32']);
    expect(element.querySelector('erp-icon-button')).toBeNull();
    await expectNoAxeViolations(element);
  });

  it('has one total without a VAT line, and none while the prices are not known', () => {
    expect(render(proposalFigures({ vatPercent: null, vatAmount: null, totalWithVat: null })).sums()).toEqual(['Total USD 2,940.30']);
    expect(render(unpricedFigures()).sums()).toEqual([]);
  });

  it('says that an item is not quoted', () => {
    expect(render(proposalFigures({ items: [valveOffer(), notQuotedOffer(4)] })).rows()[1]).toContain('Not quoted');
  });

  it('has an item put in other words, and marks the one that is', () => {
    const { fixture, element, rows } = render(proposalFigures({ items: [gasketOffer({ manufacturer: null }), valveOffer()] }), true);
    const opened = vi.fn();
    fixture.componentInstance.itemOpened.subscribe(opened);

    buttonByName(element, 'Change how item 2 reads').click();

    expect(opened).toHaveBeenCalledExactlyOnceWith(expect.objectContaining({ number: 2 }));
    expect(rows().map((row) => row.includes('Changed for this proposal'))).toEqual([true, false]);
  });
});
