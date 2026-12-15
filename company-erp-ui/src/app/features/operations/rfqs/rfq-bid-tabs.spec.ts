import { TestBed } from '@angular/core/testing';
import { FormControl, FormGroup, Validators } from '@angular/forms';
import { FileDownloads } from '@erp/core';
import { ModalService, provideValidationMessages } from '@erp/ui';
import { of } from 'rxjs';
import { afterEach, beforeEach, vi } from 'vitest';
import { expectNoAxeViolations } from '../../../../testing/axe';
import { buttonByName, fieldByLabel, textOf, typeInto } from '../../../../testing/dom';
import { chooseOption } from '../../../../testing/financial';
import { bidDocument } from '../../../../testing/rfq';
import { RfqBidderIcv } from './rfq-bidder-icv';
import {
  BID_VALIDATION_MESSAGES,
  bidFormValueOf,
  validDays,
  validPercent,
  type BiddingAs,
  type IcvType,
  type RfqBidDocument,
  type YesPartialNo,
} from './rfq-bid-models';
import { EMPTY_BID } from './rfq-bid-models';
import { RfqTechnicalDetails } from './rfq-technical-details';

/** The window's `bid` group, built as the window builds it. */
function bidGroup(initial = bidFormValueOf(EMPTY_BID)) {
  return new FormGroup({
    biddingAs: new FormControl<BiddingAs | null>(initial.biddingAs),
    specialInstructions: new FormControl(initial.specialInstructions, { nonNullable: true, validators: [Validators.maxLength(2000)] }),
    hasTechnicalDeviation: new FormControl<boolean | null>(initial.hasTechnicalDeviation),
    bidValidityDays: new FormControl(initial.bidValidityDays, { nonNullable: true, validators: [validDays] }),
    bidderIcvType: new FormControl<IcvType | null>(initial.bidderIcvType),
    bidderIcvScore: new FormControl(initial.bidderIcvScore, { nonNullable: true, validators: [validPercent] }),
    icvCertificateExpiry: new FormControl<string | null>(initial.icvCertificateExpiry),
    isLocalManufacturer: new FormControl<boolean | null>(initial.isLocalManufacturer),
    prequalification: new FormControl<YesPartialNo | null>(initial.prequalification),
    localSourcing: new FormControl<YesPartialNo | null>(initial.localSourcing),
    documents: new FormControl<readonly RfqBidDocument[]>(initial.documents, { nonNullable: true }),
  });
}

describe('the tabs of the bid', () => {
  const view = vi.fn();

  beforeEach(() => {
    view.mockReset();
    TestBed.configureTestingModule({ providers: [{ provide: FileDownloads, useValue: { view } }, provideValidationMessages(BID_VALIDATION_MESSAGES)] });
  });

  afterEach(() => TestBed.inject(ModalService).closeAll());

  const select = (element: HTMLElement, label: string) => [...element.querySelectorAll<HTMLElement>('erp-select')].find((each) => textOf(each).startsWith(label)) as HTMLElement;
  const radio = (element: HTMLElement, text: string) =>
    [...element.querySelectorAll<HTMLLabelElement>('label.choice')].find((label) => textOf(label).startsWith(text))?.querySelector('input') as HTMLInputElement;

  describe('Technical details', () => {
    function render(options: { editable?: boolean; group?: ReturnType<typeof bidGroup>; documents?: readonly RfqBidDocument[] } = {}) {
      const group = options.group ?? bidGroup();
      const fixture = TestBed.createComponent(RfqTechnicalDetails);
      fixture.componentRef.setInput('group', group);
      fixture.componentRef.setInput('editable', options.editable ?? true);
      fixture.componentRef.setInput('documents', options.documents ?? []);
      fixture.componentRef.setInput('upload', () => of(bidDocument(40)));
      const changed = vi.fn();
      fixture.componentInstance.documentsChange.subscribe(changed);
      fixture.detectChanges();
      return { fixture, group, element: fixture.nativeElement as HTMLElement, changed };
    }

    it('has the four answers of the sheet, by their numbers, and the six documents that can be attached', () => {
      const { element } = render();

      for (const label of ['3.1 Representing Agent / Direct Bidding', '3.5 Technical offer has deviation', '3.6 Bid validity (in days)', '3.2 Special instructions to the bidder']) {
        expect(textOf(element), label).toContain(label);
      }
      expect(textOf(element)).toContain('Documents to attach');
      expect([...element.querySelectorAll('tbody tr')]).toHaveLength(6);
    });

    it('holds what is chosen and typed in the form: Agent or Direct, Yes or No, the days, the instructions', async () => {
      const { element, group } = render();

      await chooseOption(element, '3.1 Representing Agent', 'Direct');
      await chooseOption(element, '3.5 Technical offer has deviation', 'No');
      typeInto(fieldByLabel(element, '3.6 Bid validity'), '30');
      typeInto(fieldByLabel(element, '3.2 Special instructions'), 'Deliver in two lots.');

      expect(group.getRawValue()).toMatchObject({ biddingAs: 'direct', hasTechnicalDeviation: false, bidValidityDays: '30', specialInstructions: 'Deliver in two lots.' });
      expect(group.dirty).toBe(true);
    });

    it('keeps "No" as an answer, apart from nothing', () => {
      const { element } = render({ group: bidGroup({ ...bidFormValueOf(EMPTY_BID), hasTechnicalDeviation: false }) });

      expect(textOf(select(element, '3.5 Technical offer has deviation'))).toContain('No');
      // Nothing chosen says so, and is not "No".
      expect(textOf(select(element, '3.1 Representing Agent'))).toBe('3.1 Representing Agent / Direct Bidding Select');
    });

    it('can clear an answer again', async () => {
      const { element, group } = render({ group: bidGroup({ ...bidFormValueOf(EMPTY_BID), biddingAs: 'agent' }) });

      buttonByName(element, 'Clear selection').click();

      await vi.waitFor(() => expect(group.controls.biddingAs.value).toBeNull());
    });

    it('says what is wrong with the days, once it has been looked at', async () => {
      const { element, group, fixture } = render();

      typeInto(fieldByLabel(element, '3.6 Bid validity'), '1000');
      group.controls.bidValidityDays.markAsTouched();
      fixture.detectChanges();

      await vi.waitFor(() => expect(textOf(element)).toContain('Enter a whole number of days, from 1 to 999.'));
    });

    it('shows its answers as plain values, with nothing to type in, while it is only being looked at', () => {
      const { element } = render({
        editable: false,
        group: bidGroup({ ...bidFormValueOf(EMPTY_BID), biddingAs: 'direct', hasTechnicalDeviation: false, bidValidityDays: '30', specialInstructions: 'Deliver in two lots.' }),
      });

      expect(element.querySelectorAll('input, textarea').length).toBe(0);
      for (const shown of ['Direct', 'No', '30', 'Deliver in two lots.']) {
        expect(textOf(element), shown).toContain(shown);
      }
    });

    it('passes the documents on, as the whole list, when one is removed', () => {
      const attached = bidDocument(31);
      const { element, changed } = render({ documents: [attached, bidDocument(32, { kind: 'catalogue' })] });

      buttonByName(element, 'Remove, 3.3 Technical bid details').click();

      expect(changed).toHaveBeenCalledExactlyOnceWith([expect.objectContaining({ id: 32, kind: 'catalogue' })]);
    });

    it('has no accessibility violations', async () => {
      const { element } = render({ documents: [bidDocument(31)] });

      await expectNoAxeViolations(element);
    });

    it('has none while it is only being looked at', async () => {
      const { element } = render({ editable: false, documents: [bidDocument(31)] });

      await expectNoAxeViolations(element);
    });
  });

  describe('Bidder ICV', () => {
    function render(options: { editable?: boolean; group?: ReturnType<typeof bidGroup>; documents?: readonly RfqBidDocument[] } = {}) {
      const group = options.group ?? bidGroup();
      const fixture = TestBed.createComponent(RfqBidderIcv);
      fixture.componentRef.setInput('group', group);
      fixture.componentRef.setInput('editable', options.editable ?? true);
      fixture.componentRef.setInput('documents', options.documents ?? []);
      fixture.componentRef.setInput('upload', () => of(bidDocument(40)));
      fixture.detectChanges();
      return { fixture, group, element: fixture.nativeElement as HTMLElement };
    }

    it('has the answers of the sheet, by their numbers, and the two documents that can be attached', () => {
      const { element } = render();

      for (const label of ['3.11.1 Type', '3.11.2 ICV certificate score (%)', '3.11.4 ICV certificate expiry date', '3.11.6 If bidding as a local manufacturer', '3.11.7 Confirm you are prequalified', '3.11.8 If bidding as a local manufacturer, confirm']) {
        expect(textOf(element), label).toContain(label);
      }
      expect([...element.querySelectorAll('tbody tr')].map((row) => textOf(row.children[0]))).toEqual(['3.11.3', '3.11.5']);
    });

    it('holds the type, the score and the date that were chosen and typed', async () => {
      const { element, group } = render();

      await chooseOption(element, '3.11.1 Type', 'Goods Manufacturer');
      typeInto(fieldByLabel(element, '3.11.2 ICV certificate score'), '70.3');
      typeInto(fieldByLabel(element, '3.11.4 ICV certificate expiry date'), '2027-12-31');

      expect(group.getRawValue()).toMatchObject({ bidderIcvType: 'goods_manufacturer', bidderIcvScore: '70.3', icvCertificateExpiry: '2027-12-31' });
    });

    it('lists the long choices in full, with "Not answered" first, and holds the one that is chosen', () => {
      const { element, group } = render();

      expect(element.querySelectorAll('[role="radiogroup"]')).toHaveLength(3);
      for (const first of element.querySelectorAll('[role="radiogroup"]')) {
        expect(textOf(first.querySelector('label.choice') as Element)).toBe('Not answered');
      }
      expect(textOf(element)).toContain('Partially yes, confirm that products will be sourced from the UAE and that above 50% of the total cost is sourced from the UAE (attach a list clarifying which items)');

      radio(element, 'Yes, bidding as a local manufacturer').click();
      radio(element, 'Partially prequalified').click();
      radio(element, 'Not confirmed').click();

      expect(group.getRawValue()).toMatchObject({ isLocalManufacturer: true, prequalification: 'partial', localSourcing: 'no' });
    });

    it('clears a choice by "Not answered", and keeps "Not bidding" as an answer, apart from nothing', () => {
      const { element, group } = render({ group: bidGroup({ ...bidFormValueOf(EMPTY_BID), isLocalManufacturer: false, prequalification: 'yes' }) });

      expect(radio(element, 'Not bidding as a local manufacturer').checked).toBe(true);
      expect(radio(element, 'Not answered').checked).toBe(false);

      const answered = [...element.querySelectorAll<HTMLInputElement>('[role="radiogroup"]')[1].querySelectorAll('input')];
      answered[0].click();

      expect(group.controls.prequalification.value).toBeNull();
      expect(group.controls.isLocalManufacturer.value).toBe(false);
    });

    it('says what is wrong with the score, once it has been looked at', async () => {
      const { element, group, fixture } = render();

      typeInto(fieldByLabel(element, '3.11.2 ICV certificate score'), '120');
      group.controls.bidderIcvScore.markAsTouched();
      fixture.detectChanges();

      await vi.waitFor(() => expect(textOf(element)).toContain('Enter a percentage from 0 to 100, with at most two decimals.'));
    });

    it('shows its answers as plain values, with nothing to choose or type, while it is only being looked at', () => {
      const { element } = render({
        editable: false,
        group: bidGroup({ ...bidFormValueOf(EMPTY_BID), bidderIcvType: 'service_provider', bidderIcvScore: '70.3', isLocalManufacturer: false, prequalification: 'partial', localSourcing: 'yes' }),
      });

      expect(element.querySelectorAll('input, textarea, [role="radiogroup"]').length).toBe(0);
      for (const shown of ['Service Provider', '70.3', 'Not bidding as a local manufacturer', 'Partially prequalified for the product group']) {
        expect(textOf(element), shown).toContain(shown);
      }
    });

    it('has no accessibility violations', async () => {
      const { element } = render({ documents: [bidDocument(33, { kind: 'icv_certificate' })] });

      await expectNoAxeViolations(element);
    });

    it('has none while it is only being looked at', async () => {
      const { element } = render({ editable: false, group: bidGroup({ ...bidFormValueOf(EMPTY_BID), isLocalManufacturer: true }) });

      await expectNoAxeViolations(element);
    });
  });
});
