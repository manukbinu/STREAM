import { Component, signal, viewChild } from '@angular/core';
import { TestBed } from '@angular/core/testing';
import { provideValidationMessages } from '@erp/ui';
import { vi } from 'vitest';
import { expectNoAxeViolations } from '../../../../testing/axe';
import { comparisonDetail, comparisonFigures, comparisonRate, figuresWithoutCurrency } from '../../../../testing/comparison';
import { buttonByName, fieldByLabel, textOf, typeInto } from '../../../../testing/dom';
import { wordsUnder } from '../../../../testing/item-lines';
import { COMPARISON_MESSAGES, ComparisonDecisions } from './comparison-decisions';
import type { ComparisonFigures } from './comparison-models';
import { ComparisonRates } from './comparison-rates';

@Component({
  imports: [ComparisonRates],
  providers: [provideValidationMessages(COMPARISON_MESSAGES)],
  template: `<erp-comparison-rates [figures]="figures()" [decisions]="decisions" [busy]="busy()" [renewing]="renewing()" (renew)="renewed()" />`,
})
class Host {
  readonly figures = signal<ComparisonFigures>(comparisonFigures());
  readonly decisions = new ComparisonDecisions();
  readonly busy = signal(false);
  readonly renewing = signal(false);
  readonly renewed = vi.fn();
  readonly rates = viewChild.required(ComparisonRates);

  show(figures: ComparisonFigures): void {
    this.figures.set(figures);
    this.decisions.fill(comparisonDetail({ figures }));
  }
}

describe('ComparisonRates', () => {
  function create(figures: ComparisonFigures = comparisonFigures()) {
    const fixture = TestBed.createComponent(Host);
    fixture.componentInstance.show(figures);
    fixture.detectChanges();
    const element = fixture.nativeElement as HTMLElement;
    const field = (label: string) => fieldByLabel(element, label) as HTMLInputElement;
    const type = (label: string, text: string) => {
      typeInto(field(label), text);
      fixture.detectChanges();
    };
    return { fixture, host: fixture.componentInstance, element, field, type };
  }

  const labels = (element: HTMLElement) => [...element.querySelectorAll('label')].map((label) => textOf(label));

  it('asks what to compare in, and has a rate for every other currency that is quoted in, with the day it is of', async () => {
    const { element, field } = create(comparisonFigures({ rates: [comparisonRate(), comparisonRate({ currency: 'JPY', rate: 0.00618655, todays: 0.00618655, asOf: null })] }));

    expect(labels(element)).toEqual(['Compare in', '1 EUR in USD', '1 JPY in USD']);
    expect(field('Compare in').value).toBe('USD');
    expect(field('1 EUR in USD').value).toBe('1.0859');
    expect(wordsUnder(field('1 EUR in USD'))).toBe('Rate of 22 Dec 2026');
    expect(wordsUnder(field('1 JPY in USD'))).toBe("Today's rate");
    expect(textOf(element)).toContain('Rates by open.er-api.com.');
    await expectNoAxeViolations(element);
  });

  it('has no rates while the currency is still to be chosen, and none when everybody quotes in it', () => {
    const open = create(figuresWithoutCurrency());
    expect(labels(open.element)).toEqual(['Compare in']);
    expect(open.element.querySelector('button')).toBeNull();

    const alike = create(comparisonFigures({ rates: [] }));
    expect(labels(alike.element)).toEqual(['Compare in']);
    expect(alike.element.querySelector('button')).toBeNull();
  });

  it('writes the currency in capitals', () => {
    const { field, type, host } = create();
    type('Compare in', 'aed');

    expect(field('Compare in').value).toBe('AED');
    expect(host.decisions.input().currency).toBe('AED');
  });

  it('says that a rate is typed, with the one of the day beside it, and takes that again when the field is emptied', () => {
    const { field, type, host } = create();
    type('1 EUR in USD', '1.1');
    expect(wordsUnder(field('1 EUR in USD'))).toBe("Typed. Today's rate is 1.0859.");
    expect(host.decisions.input().rates).toEqual([{ currency: 'EUR', rate: 1.1 }]);

    type('1 EUR in USD', '');
    expect(wordsUnder(field('1 EUR in USD'))).toBe("Today's rate");
    expect(field('1 EUR in USD').placeholder).toBe('1.0859');
    expect(host.decisions.input().rates).toEqual([{ currency: 'EUR', rate: null }]);
  });

  it('says it of one that was typed before, too, and only that when nobody knows the day\'s', () => {
    const { field } = create(comparisonFigures({ rates: [comparisonRate({ byHand: true, asOf: null, todays: null })] }));

    expect(wordsUnder(field('1 EUR in USD'))).toBe('Typed.');
  });

  it('asks for a rate that nobody knows', () => {
    const { field } = create(comparisonFigures({ rates: [comparisonRate({ rate: null, asOf: null, todays: null })] }));

    expect(field('1 EUR in USD').value).toBe('');
    expect(wordsUnder(field('1 EUR in USD'))).toBe('No rate is known for EUR. Type one.');
  });

  it('says what is wrong with one that cannot be read', () => {
    const { field, type, host, fixture } = create();
    type('1 EUR in USD', '1,1');
    host.decisions.form.markAllAsTouched();
    fixture.detectChanges();

    expect(wordsUnder(field('1 EUR in USD'))).toBe('Enter a rate above zero, such as 1.0859.');
  });

  it('asks for the rates of the day, once at a time', () => {
    const { element, host, fixture } = create();
    const button = () => buttonByName(element, "Use today's rates");
    button().click();
    expect(host.renewed).toHaveBeenCalledOnce();

    host.busy.set(true);
    fixture.detectChanges();
    button().click();
    expect(host.renewed).toHaveBeenCalledOnce();
  });
});
