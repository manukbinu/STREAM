import { computed, signal } from '@angular/core';
import { toSignal } from '@angular/core/rxjs-interop';
import { FormArray, FormGroup, FormRecord, Validators, type FormControl, type ValidationErrors, type ValidatorFn } from '@angular/forms';
import { textOrNull } from '@erp/core/records';
import type { ValidationMessages } from '@erp/ui';
import { RATE_MESSAGES, RateFields, type ExchangeRate, type RateSource } from '../record-parts/exchange-rates';
import { filled, keepInStep } from '../record-parts/form-parts';
import type { Decisions } from '../record-parts/live-figures';
import { CHARGE_MESSAGES, chargesOf, lineOfCharge, type ChargeLine } from './charge-lines';
import {
  MAX_COST_REMARKS,
  parsePercent,
  type CostCharge,
  type CostChargeInput,
  type CostFigures,
  type CostItem,
  type CostSheetDetail,
  type CostSheetInput,
} from './cost-sheet-models';

/** A percentage may be left empty: that nobody has entered it is not wrong before the sheet is submitted, and an item without one takes the sheet's. */
export const percentage: ValidatorFn = (control): ValidationErrors | null => {
  const typed = String(control.value ?? '').trim();
  return typed === '' || parsePercent(typed) !== null ? null : { percentage: true };
};

/** The words for what can be wrong with what is typed in a cost sheet. */
export const COST_MESSAGES: ValidationMessages = { ...RATE_MESSAGES, ...CHARGE_MESSAGES };

/** A percentage as it stands in its field; nothing for none. */
export const percentText = (percent: number | null): string => (percent === null ? '' : new Intl.NumberFormat('en-US', { useGrouping: false, maximumFractionDigits: 3 }).format(percent));

/** What the server says is wrong, by the name of what was sent. */
type FieldErrors = Readonly<Record<string, readonly string[]>>;

/** What is set for one item alone. */
export interface ItemTerms {
  /** Null to take the profit of the sheet. */
  readonly profitPercent: number | null;
  readonly charges: readonly CostChargeInput[];
}

const inputOf = ({ chargeTypeId, description, basis, value, currency }: CostCharge): CostChargeInput => ({ chargeTypeId, description, basis, value, currency });

const ownTerms = (item: CostItem): FormControl<ItemTerms> => filled<ItemTerms>({ profitPercent: item.ownProfitPercent, charges: item.ownCharges.map(inputOf) });

/**
 * Everything a person decides in a cost sheet, as one form: the charges for the whole RFQ, the profit, what is set for single items, the exchange rates of the charges, and the remarks. So the window
 * knows whether something is unsaved, and what is sent to be worked out, to be saved and to submit the sheet with is always the same (`input`). Nothing is worked out here: the figures are the
 * server's, and `follow` keeps the form in step with them.
 *
 * It is made in an injection context (a field of the window), because it tells its changes as signals.
 */
export class CostDecisions implements Decisions<CostFigures, CostSheetInput, Pick<CostSheetDetail, 'figures' | 'remarks'>> {
  readonly rateFields = new RateFields();
  readonly form = new FormGroup({
    charges: new FormArray<ChargeLine>([]),
    profitPercent: filled('', percentage),
    items: new FormRecord<FormControl<ItemTerms>>({}),
    rates: this.rateFields.record,
    remarks: filled('', Validators.maxLength(MAX_COST_REMARKS)),
  });

  private readonly changed = toSignal(this.form.events);

  /** Something was decided and is not saved. */
  readonly dirty = computed(() => {
    this.changed();
    return this.form.dirty;
  });

  /** Where the rate of each currency is from, by the currency. */
  readonly rateSources = computed<Readonly<Record<string, RateSource>>>(() => {
    this.changed();
    return this.rateFields.sources();
  });

  /** What each charge for the whole RFQ comes to, by its line. A line that did not count has none. */
  readonly amounts = signal<ReadonlyMap<ChargeLine, number | null>>(new Map());

  // --- in step with the server ----------------------------------------------------------------------------------------------------------

  /** Makes what is saved what the form holds. */
  fill({ figures, remarks }: Pick<CostSheetDetail, 'figures' | 'remarks'>): void {
    const { charges, profitPercent, items } = this.form.controls;
    this.rateFields.clear();
    keepInStep(items, new Map<string, CostItem>(), ownTerms);
    charges.clear({ emitEvent: false });
    figures.charges.forEach((charge) => charges.push(lineOfCharge(charge, figures.currency), { emitEvent: false }));
    profitPercent.setValue(percentText(figures.profitPercent));
    this.form.controls.remarks.setValue(remarks ?? '');
    this.follow(figures);
    this.form.markAsPristine();
    this.form.markAsUntouched();
  }

  /**
   * Keeps the form in step with what was worked out: a currency that a charge is in has a rate of its own, an item the comparison has offered since is there, and each charge has what it comes to. What
   * the person decided stays.
   */
  follow(figures: CostFigures): void {
    this.rateFields.follow(figures.rates);
    keepInStep(this.form.controls.items, new Map(figures.items.map((item) => [item.key, item])), ownTerms);
    // The figures are those of what the lines say now (an answer to anything older is dropped), so the charges stand in the order of the lines that count.
    const { lines } = chargesOf(this.form.controls.charges);
    this.amounts.set(new Map(lines.map((line, position) => [line, figures.charges[position]?.amount ?? null])));
    this.form.updateValueAndValidity();
  }

  // --- what a person decides --------------------------------------------------------------------------------------------------------------

  /** What is set for an item alone, worked out already or not. */
  termsOf(item: CostItem): ItemTerms {
    return this.form.controls.items.controls[item.key]?.value ?? ownTerms(item).value;
  }

  /** Sets the charges and the profit of one item. It is marked as touched first, as a field is that is typed in: only such items are sent. */
  setTerms(item: CostItem, terms: ItemTerms): void {
    const control = this.form.controls.items.controls[item.key];
    if (control !== undefined && JSON.stringify(control.value) !== JSON.stringify(terms)) {
      control.markAsDirty();
      control.setValue(terms);
    }
  }

  /** Takes the day's rate for every currency the source knows, whatever was typed. False when it knows none. */
  useTodaysRates(rates: readonly ExchangeRate[]): boolean {
    return this.rateFields.useTodays(rates);
  }

  // --- what is sent -----------------------------------------------------------------------------------------------------------------------

  /** Another one as soon as anything is decided that the figures depend on; null while the profit or a rate cannot be read, because nothing can be worked out with it. */
  readonly asked = computed(() => {
    this.changed();
    const { profitPercent, rates } = this.form.controls;
    return profitPercent.valid && rates.valid ? JSON.stringify(this.question()) : null;
  });

  /** What is sent to be worked out: everything but the remarks, which no figure depends on. */
  question(): CostSheetInput {
    return { ...this.input(), remarks: null };
  }

  /** What is decided, as the server takes it: the charges for the whole RFQ all together; an item and a rate only when somebody touched them, because one that is left out stays as it is. */
  input(): CostSheetInput {
    const { charges, profitPercent, items, remarks } = this.form.controls;
    return {
      profitPercent: parsePercent(profitPercent.value),
      charges: chargesOf(charges).inputs,
      items: Object.entries(items.controls)
        .filter(([, item]) => item.dirty)
        .map(([key, item]) => ({ key, ...item.value })),
      rates: this.rateFields.input(),
      remarks: textOrNull(remarks.value),
    };
  }

  /**
   * The words of the server about what was sent, put where the form finds them: "charges[1].value" is the value of the line the second charge is on, "rates[0].rate" the field of the currency that was
   * sent first. What has no field here (what is set for one item, the charges as a whole) is a sentence for the alert above the form.
   */
  place(errors: FieldErrors, sent: CostSheetInput, items: readonly CostItem[]): FieldErrors {
    const placed: Record<string, readonly string[]> = {};
    for (const [name, messages] of Object.entries(errors)) {
      const { field, about } = this.locate(name, sent, items);
      const place = field ?? about ?? `About ${name}`;
      placed[place] = [...(placed[place] ?? []), ...(field === null && about !== null ? messages.map((message) => `${about}: ${message}`) : messages)];
    }
    return placed;
  }

  /** The same as sentences that say what they are about, for where they do not stand beside a field. */
  sentences(errors: FieldErrors, sent: CostSheetInput, items: readonly CostItem[]): readonly string[] {
    const said = Object.entries(errors).flatMap(([name, messages]) => {
      const { about } = this.locate(name, sent, items);
      return messages.map((message) => (about === null ? message : `${about}: ${message}`));
    });
    return [...new Set(said)];
  }

  /** The field of the form that the server means by a name, and what a person calls it. */
  private locate(name: string, sent: CostSheetInput, items: readonly CostItem[]): { readonly field: string | null; readonly about: string | null } {
    const [, list, position, rest] = /^(charges|items|rates)\[(\d+)\]\.?(.*)$/i.exec(name) ?? [];
    const at = Number(position);
    switch (list?.toLowerCase()) {
      case 'charges': {
        const { charges } = this.form.controls;
        const line = charges.controls.indexOf(chargesOf(charges).lines[at]);
        return line < 0 ? { field: null, about: null } : { field: `charges[${line}].${rest}`, about: `Charge ${line + 1}` };
      }
      case 'items': {
        const item = items.find((one) => one.key === sent.items[at]?.key);
        return { field: null, about: item === undefined ? null : `Item ${item.number}` };
      }
      case 'rates': {
        const currency = sent.rates[at]?.currency;
        return currency === undefined ? { field: null, about: null } : { field: `rates.${currency}.text`, about: `The rate of ${currency}` };
      }
      default:
        return { field: name === 'profitPercent' || name === 'remarks' ? name : null, about: null };
    }
  }
}
