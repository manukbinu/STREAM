import { Component, signal } from '@angular/core';
import { TestBed } from '@angular/core/testing';
import { TextInput, provideValidationMessages } from '@erp/ui';
import { vi } from 'vitest';
import { expectNoAxeViolations } from '../../../../testing/axe';
import { comparisonRate } from '../../../../testing/comparison';
import { buttonByName, fieldByLabel, textOf, typeInto } from '../../../../testing/dom';
import { wordsUnder } from '../../../../testing/item-lines';
import { ExchangeRates } from './exchange-rate-fields';
import { RATE_MESSAGES, RateFields, type ExchangeRate, type RateSource } from './exchange-rates';

@Component({
  imports: [ExchangeRates, TextInput],
  providers: [provideValidationMessages(RATE_MESSAGES)],
  template: `
    <erp-exchange-rates [into]="into()" [rates]="rates()" [fields]="fields" [sources]="sources()" [renewing]="renewing()" [busy]="renewing()" (renew)="renew()">
      <erp-text-input label="Profit (%)" />
    </erp-exchange-rates>
  `,
})
class Host {
  readonly into = signal<string | null>('USD');
  readonly rates = signal<readonly ExchangeRate[]>([]);
  readonly fields = new RateFields();
  readonly sources = signal<Readonly<Record<string, RateSource>>>({});
  readonly renewing = signal(false);
  readonly renew = vi.fn();

  show(rates: readonly ExchangeRate[]): void {
    this.fields.follow(rates);
    this.rates.set(rates);
    this.sources.set(this.fields.sources());
  }
}

/** What a comparison makes of it (which fields it has, and what stands under each) is in `price-comparisons/comparison-rates.spec.ts`. */
describe('ExchangeRates', () => {
  function create(...rates: ExchangeRate[]) {
    const fixture = TestBed.createComponent(Host);
    const host = fixture.componentInstance;
    host.show(rates);
    fixture.detectChanges();
    const element = fixture.nativeElement as HTMLElement;
    return { fixture, host, element, labels: () => [...element.querySelectorAll('label')].map((label) => textOf(label)) };
  }

  it('has the fields that belong with the rates before them, and those alone while no rate is needed', async () => {
    const { host, fixture, element, labels } = create();
    expect(labels()).toEqual(['Profit (%)']);
    expect(element.querySelector('button')).toBeNull();

    host.show([comparisonRate(), comparisonRate({ currency: 'JPY', rate: 0.0062 })]);
    fixture.detectChanges();
    expect(labels()).toEqual(['Profit (%)', '1 EUR in USD', '1 JPY in USD']);
    expect(textOf(element)).toContain('Rates by open.er-api.com.');
    await expectNoAxeViolations(element);
  });

  it('has none while there is no currency a rate could be into', () => {
    const { host, fixture, labels } = create(comparisonRate());
    host.into.set(null);
    fixture.detectChanges();

    expect(labels()).toEqual(['Profit (%)']);
  });

  it('says where each rate is from as the person has decided it', () => {
    const { host, fixture, element } = create(comparisonRate());
    const field = () => fieldByLabel(element, '1 EUR in USD') as HTMLInputElement;
    expect(wordsUnder(field())).toBe('Rate of 22 Dec 2026');

    typeInto(field(), '1.1');
    host.sources.set(host.fields.sources());
    fixture.detectChanges();
    expect(wordsUnder(field())).toBe("Typed. Today's rate is 1.0859.");
  });

  it('asks for the day\'s rates, and not again while they are being read', () => {
    const { host, fixture, element } = create(comparisonRate());
    buttonByName(element, "Use today's rates").click();
    host.renewing.set(true);
    fixture.detectChanges();
    element.querySelector('button')?.click();

    expect(host.renew).toHaveBeenCalledOnce();
  });
});
