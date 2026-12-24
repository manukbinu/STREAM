import { FormGroup, FormRecord, type FormControl, type ValidationErrors, type ValidatorFn } from '@angular/forms';
import { formatDate, localDay, toInstant, type ValidationMessages } from '@erp/ui';
import { filled, keepInStep } from './form-parts';

/**
 * What one unit of a foreign currency is worth in the currency a record is worked out in (a price comparison, docs/adr/0069; a cost sheet, docs/adr/0070). The server says which currencies need a
 * rate and knows the day's; a person can type another, which is then said wherever the rate is shown.
 */
export interface ExchangeRate {
  readonly currency: string;
  /** Null when nobody knows it: what is in that currency is not counted then. */
  readonly rate: number | null;
  /** A person typed it. */
  readonly byHand: boolean;
  /** When the source last changed the rate that is used; null for one that was typed. */
  readonly asOf: string | null;
  /** What the source says now; null when it cannot be reached or does not know the currency. */
  readonly todays: number | null;
}

/** A rate of null takes the day's. A currency that is left out keeps the rate it has. */
export interface ExchangeRateInput {
  readonly currency: string;
  readonly rate: number | null;
}

// --- in words ---------------------------------------------------------------------------------------------------------------------------

/** "22 Dec 2026", in the person's own time. */
export const rateDay = (moment: string): string => {
  const instant = toInstant(moment);
  return instant === null ? moment : formatDate(localDay(instant));
};

/** An exchange rate as it is typed: plain digits, whatever its size ("0.0000082", never "8.2e-6"). */
export const rateText = (rate: number): string => new Intl.NumberFormat('en-US', { useGrouping: false, maximumFractionDigits: 12 }).format(rate);

/** Where the rate that is used is from, in a few words: "typed", or the day it is of. */
export const rateOrigin = (rate: Pick<ExchangeRate, 'byHand' | 'asOf'>): string | null => (rate.byHand ? 'typed' : rate.asOf === null ? null : `rate of ${rateDay(rate.asOf)}`);

/** "1 EUR = 1.0859 USD, rate of 22 Dec 2026": a rate in one line, for a record that is only looked at. Null for one that nobody knows. */
export const rateWords = (rate: ExchangeRate, into: string | null): string | null =>
  rate.rate === null ? null : [`1 ${rate.currency} = ${rateText(rate.rate)} ${into ?? ''}`.trim(), rateOrigin(rate)].filter(Boolean).join(', ');

/** An exchange rate as a person types it: digits with at most twelve decimals after a point, above zero. Null for anything else: it is said beside the field and never guessed. */
export function parseRate(text: string): number | null {
  const typed = text.trim();
  if (!/^\d{1,10}(\.\d{1,12})?$/.test(typed)) {
    return null;
  }
  const rate = Number(typed);
  return rate > 0 && rate <= 1_000_000_000 ? rate : null;
}

// --- as a person decides about them --------------------------------------------------------------------------------------------------------

/** Where the rate of a currency is from: it is the one the record has, the day's, or what the person typed. */
export type RateSource = 'kept' | 'today' | 'typed';

export interface RateControls {
  /** The rate as text, so that what is typed stays as it was typed. */
  readonly text: FormControl<string>;
  readonly source: FormControl<RateSource>;
}

const exchangeRate: ValidatorFn = (control): ValidationErrors | null => {
  const typed = String(control.value ?? '').trim();
  return typed === '' || parseRate(typed) !== null ? null : { exchangeRate: true };
};

/** The words for what can be wrong with a rate that is typed. */
export const RATE_MESSAGES: ValidationMessages = { exchangeRate: () => 'Enter a rate above zero, such as 1.0859.' };

const shownRate = ({ rate }: ExchangeRate): string => (rate === null ? '' : rateText(rate));

function rateGroup(rate: ExchangeRate): FormGroup<RateControls> {
  const group = new FormGroup<RateControls>({ text: filled(shownRate(rate), exchangeRate), source: filled<RateSource>('kept') });
  // Whoever empties the field wants no rate of their own: the day's is taken again.
  group.controls.text.valueChanges.subscribe((text) => group.controls.source.setValue(text.trim() === '' ? 'today' : 'typed'));
  return group;
}

/** The exchange rates in the form of a record: a field for each currency that needs one, and where its rate is from. Which currencies those are is the server's to say (`follow`). */
export class RateFields {
  /** A group for each currency, by its code: the part of the record's form that holds them. */
  readonly record = new FormRecord<FormGroup<RateControls>>({});

  /** Where the rate of each currency is from, by the currency, as it is now. */
  sources(): Readonly<Record<string, RateSource>> {
    return Object.fromEntries(Object.entries(this.record.controls).map(([currency, { controls }]) => [currency, controls.source.value]));
  }

  /** Starts over: nothing that was typed counts any more, and there is no field before the next `follow`. */
  clear(): void {
    keepInStep(this.record, new Map<string, ExchangeRate>(), rateGroup);
  }

  /** Rates into another currency say nothing about this one: the day's are taken, and shown as soon as they are there. */
  forget(): void {
    Object.values(this.record.controls).forEach((rate) => rate.controls.source.setValue('kept', { emitEvent: false }));
  }

  /** Keeps the fields in step with what was worked out: a currency that is new has one, and a rate the person has not touched is the one that was used. */
  follow(rates: readonly ExchangeRate[]): void {
    keepInStep(this.record, new Map(rates.map((rate) => [rate.currency, rate])), rateGroup);
    for (const rate of rates) {
      const { text, source } = this.record.controls[rate.currency].controls;
      if (source.value === 'kept' && text.value !== shownRate(rate)) {
        text.setValue(shownRate(rate), { emitEvent: false });
      }
    }
  }

  /** Takes the day's rate for every currency the source knows, whatever was typed. False when it knows none. */
  useTodays(rates: readonly ExchangeRate[]): boolean {
    const known = rates.filter((rate) => rate.todays !== null);
    for (const { currency, todays } of known) {
      const group = this.record.controls[currency];
      group?.markAsDirty();
      group?.controls.text.setValue(rateText(todays as number));
      group?.controls.source.setValue('today');
    }
    return known.length > 0;
  }

  /** What is sent of them. A rate that nobody touched is left out, and stays as it is. */
  input(): readonly ExchangeRateInput[] {
    return Object.entries(this.record.controls)
      .filter(([, { controls }]) => controls.source.value !== 'kept')
      .map(([currency, { controls }]) => ({ currency, rate: controls.source.value === 'today' ? null : parseRate(controls.text.value) }));
  }
}
