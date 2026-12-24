import { Component, signal } from '@angular/core';
import { TestBed } from '@angular/core/testing';
import { FormArray } from '@angular/forms';
import { provideValidationMessages } from '@erp/ui';
import { vi } from 'vitest';
import { expectNoAxeViolations } from '../../../../testing/axe';
import { HANDLING, SHIPPING } from '../../../../testing/cost-sheet';
import { buttonByName, fieldByLabel, textOf, typeInto, wordsOf } from '../../../../testing/dom';
import { chooseOption } from '../../../../testing/financial';
import { wordsUnder } from '../../../../testing/item-lines';
import { ChargeFields } from './charge-fields';
import { chargeLine, chargesOf, type ChargeLine } from './charge-lines';
import type { OfferedChargeTypes } from './charge-type-choices';
import { COST_MESSAGES } from './cost-decisions';
import { MAX_CHARGES } from './cost-sheet-models';

const shipping = () => chargeLine({ chargeTypeId: SHIPPING.id, value: '243', currency: 'USD' });
const crate = () => chargeLine({ chargeTypeId: HANDLING.id, description: 'Crating', value: '50', currency: 'EUR' });

@Component({
  imports: [ChargeFields],
  providers: [provideValidationMessages(COST_MESSAGES)],
  template: `
    <erp-charge-fields heading="Charges for the whole RFQ" explained="They are shared." none="No charges yet." [lines]="lines" [offered]="offered()" [known]="known()" currency="USD" [amounts]="amounts()" />
  `,
})
class Host {
  readonly lines = new FormArray<ChargeLine>([]);
  readonly offered = signal<OfferedChargeTypes | undefined>({ types: [SHIPPING, HANDLING], failed: false });
  readonly known = signal<readonly { readonly chargeTypeId: number; readonly chargeTypeName: string }[]>([]);
  readonly amounts = signal<ReadonlyMap<ChargeLine, number | null> | null>(null);
}

describe('ChargeFields', () => {
  async function create(...lines: ChargeLine[]) {
    const fixture = TestBed.createComponent(Host);
    lines.forEach((line) => fixture.componentInstance.lines.push(line));
    const settle = async () => {
      fixture.detectChanges();
      await Promise.resolve();
      fixture.detectChanges();
    };
    await settle();
    const element = fixture.nativeElement as HTMLElement;
    const charges = () => [...element.querySelectorAll<HTMLElement>('[role="group"]')].filter((group) => group.getAttribute('aria-label')?.startsWith('Charge '));
    const charge = (number: number) => charges()[number - 1];
    const field = (number: number, label: string) => fieldByLabel(charge(number), label) as HTMLInputElement;
    const press = async (name: string) => {
      buttonByName(element, name).click();
      await settle();
    };
    const basis = async (number: number, label: string) => {
      ([...charge(number).querySelectorAll<HTMLElement>('[role="radio"]')].find((option) => textOf(option) === label) as HTMLElement).click();
      await settle();
    };
    return { fixture, host: fixture.componentInstance, element, charges, charge, field, press, basis, settle };
  }

  it('says that there are none yet, and what becomes of them', async () => {
    const { element, charges } = await create();

    expect(charges()).toEqual([]);
    expect(wordsOf(element)).toContain('Charges for the whole RFQ They are shared.');
    expect(wordsOf(element)).toContain('No charges yet.');
    await expectNoAxeViolations(element);
  });

  it('has a line of fields for each, by its place: the type, what it is, how it is reckoned and how much', async () => {
    const { element, charges, charge, field } = await create(shipping(), crate());

    expect(charges().map((each) => each.getAttribute('aria-label'))).toEqual(['Charge 1', 'Charge 2']);
    expect(textOf(charge(1).querySelector('[role="combobox"]') as HTMLElement)).toBe('Shipping');
    expect([field(1, 'Description').value, field(1, 'Amount').value, field(1, 'Currency').value]).toEqual(['', '243', 'USD']);
    expect([field(2, 'Description').value, field(2, 'Amount').value, field(2, 'Currency').value]).toEqual(['Crating', '50', 'EUR']);
    await expectNoAxeViolations(element);
  });

  it('takes a new one, in the currency of the cost sheet, and goes on at its type', async () => {
    const { host, press, charge, field, settle } = await create(shipping());

    await press('Add charge');

    expect(field(2, 'Currency').value).toBe('USD');
    expect(document.activeElement).toBe(charge(2).querySelector('[role="combobox"]'));
    expect(host.lines.dirty).toBe(true);
    expect(chargesOf(host.lines).inputs).toHaveLength(1);

    await chooseOption(charge(2), 'Type', 'Handling');
    typeInto(field(2, 'Amount'), '50');
    typeInto(field(2, 'Currency'), 'eur');
    await settle();
    expect(field(2, 'Currency').value).toBe('EUR');
    expect(chargesOf(host.lines).inputs[1]).toEqual({ chargeTypeId: HANDLING.id, description: null, basis: 'amount', value: 50, currency: 'EUR' });
  });

  it('takes one away, and goes on at the one that is in its place, or at Add charge when none is left', async () => {
    const { host, element, press, charge, charges } = await create(shipping(), crate());

    await press('Remove charge 1');
    expect(charges()).toHaveLength(1);
    expect(textOf(charge(1).querySelector('[role="combobox"]') as HTMLElement)).toBe('Handling');
    expect(document.activeElement).toBe(charge(1).querySelector('[role="combobox"]'));

    await press('Remove charge 1');
    expect(wordsOf(element)).toContain('No charges yet.');
    expect(document.activeElement).toBe(buttonByName(element, 'Add charge'));
    expect(host.lines.dirty).toBe(true);
  });

  it('asks for a percentage and no currency when it is a percentage of the cost', async () => {
    const { charge, basis, field, host } = await create(crate());
    await basis(1, '% of cost');

    expect([...charge(1).querySelectorAll('label')].map((label) => textOf(label))).not.toContain('Currency');
    typeInto(field(1, 'Percentage'), '7.5');
    expect(chargesOf(host.lines).inputs).toEqual([{ chargeTypeId: HANDLING.id, description: 'Crating', basis: 'percentage', value: 7.5, currency: null }]);

    await basis(1, 'Amount');
    expect(field(1, 'Currency').value).toBe('EUR');
  });

  it('says what one comes to where that is not what was typed: in another currency, and as a percentage', async () => {
    const { host, field, settle } = await create(shipping(), crate(), chargeLine({ chargeTypeId: HANDLING.id, basis: 'percentage', value: '5', currency: 'USD' }), chargeLine({ currency: 'USD' }));
    const [first, second, third] = host.lines.controls;
    host.amounts.set(new Map([[first, 243], [second, 53.51], [third, 121.5]]));
    await settle();

    expect(wordsUnder(field(1, 'Amount'))).toBe('');
    expect(wordsUnder(field(2, 'Amount'))).toBe('= USD 53.51');
    expect(wordsUnder(field(3, 'Percentage'))).toBe('= USD 121.50');
    expect(wordsUnder(field(4, 'Amount'))).toBe('');
  });

  it('says beside each box what is wrong with it, once a person is through with the line', async () => {
    const { host, charge, field, settle, element } = await create(chargeLine({ description: 'Sea freight', value: '12,5', currency: 'US' }));
    host.lines.markAllAsTouched();
    await settle();

    expect(textOf(charge(1).querySelector('erp-select') as HTMLElement)).toContain('Choose the type.');
    expect(wordsUnder(field(1, 'Amount'))).toBe('Enter an amount such as 1250.50.');
    expect(wordsUnder(field(1, 'Currency'))).toBe('Three letters, such as USD.');
    await expectNoAxeViolations(element);
  });

  it('still calls a type by its name that is no longer offered', async () => {
    const { host, charge, settle } = await create(chargeLine({ chargeTypeId: 99, value: '5', currency: 'USD' }));
    host.known.set([{ chargeTypeId: 99, chargeTypeName: 'Demurrage' }, { chargeTypeId: SHIPPING.id, chargeTypeName: 'Shipping' }]);
    await settle();

    expect(textOf(charge(1).querySelector('[role="combobox"]') as HTMLElement)).toBe('Demurrage');
  });

  it('says why there is no type to choose: none was added yet, or they could not be read', async () => {
    const { host, charge, settle } = await create(chargeLine({ currency: 'USD' }));
    const listed = async () => {
      (charge(1).querySelector('[role="combobox"]') as HTMLElement).click();
      await vi.waitFor(() => expect(document.querySelector('.cdk-overlay-container')?.textContent?.trim()).not.toBe(''));
      const words = textOf(document.querySelector('.cdk-overlay-container') as HTMLElement);
      document.dispatchEvent(new KeyboardEvent('keydown', { key: 'Escape' }));
      (charge(1).querySelector('[role="combobox"]') as HTMLElement).click();
      await settle();
      return words;
    };

    host.offered.set({ types: [], failed: false });
    await settle();
    expect(await listed()).toContain('They are added in Operations, Basic, Charge Type.');

    host.offered.set({ types: [], failed: true });
    await settle();
    expect(await listed()).toContain('The charge types could not be loaded.');
  });

  it('takes no more than the server does', async () => {
    const { element } = await create(...Array.from({ length: MAX_CHARGES }, shipping));

    expect(buttonByName(element, 'Add charge').getAttribute('aria-disabled') === 'true' || buttonByName(element, 'Add charge').disabled).toBe(true);
  });
});
