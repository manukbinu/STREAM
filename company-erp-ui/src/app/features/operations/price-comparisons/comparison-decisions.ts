import { computed } from '@angular/core';
import { toSignal } from '@angular/core/rxjs-interop';
import { FormControl, FormGroup, FormRecord, Validators } from '@angular/forms';
import { textOrNull } from '@erp/core/records';
import type { ValidationMessages } from '@erp/ui';
import { RATE_MESSAGES, RateFields, type ExchangeRate, type RateSource } from '../record-parts/exchange-rates';
import { filled, keepInStep } from '../record-parts/form-parts';
import type { Decisions } from '../record-parts/live-figures';
import { QUOTATION_MESSAGES, currencyCode, inCapitals } from '../supplier-quotations/quotation-answers';
import {
  MAX_COMPARISON_REMARKS,
  MAX_REASON,
  type ComparisonChoice,
  type ComparisonDetail,
  type ComparisonFigures,
  type ComparisonInput,
  type ComparisonItem,
} from './comparison-models';

export interface LineControls {
  readonly quantity: FormControl<number>;
  readonly unitId: FormControl<number | null>;
  readonly choice: FormControl<ComparisonChoice>;
  readonly supplierId: FormControl<number | null>;
  readonly reason: FormControl<string>;
}

type LineValue = ReturnType<FormGroup<LineControls>['getRawValue']>;

/** What is on for an item in the table: a supplier by its id, that nobody quotes it, or that it is left out. */
export type ComparisonAnswer = number | 'not_quoted' | 'left_out';

/** The words for what can be wrong with what is typed in a comparison. */
export const COMPARISON_MESSAGES: ValidationMessages = { ...QUOTATION_MESSAGES, ...RATE_MESSAGES };

const lineGroup = (item: ComparisonItem): FormGroup<LineControls> =>
  new FormGroup<LineControls>({
    quantity: filled(item.quantity),
    unitId: new FormControl(item.unitId),
    choice: filled(item.choice),
    supplierId: new FormControl(item.chosenSupplierId),
    reason: filled(item.reason ?? '', Validators.maxLength(MAX_REASON)),
  });

/**
 * Everything a person decides in a comparison, as one form: the currency, the exchange rates, what is selected for each item with its quantity and the reason, and the remarks. So the window knows
 * whether something is unsaved, and what is sent to be worked out, to be saved and to complete the comparison with is always the same (`input`). Nothing is worked out here: the figures are the
 * server's, and `follow` keeps the form in step with them.
 *
 * It is made in an injection context (a field of the window), because it tells its changes as signals.
 */
export class ComparisonDecisions implements Decisions<ComparisonFigures, ComparisonInput, Pick<ComparisonDetail, 'figures' | 'remarks'>> {
  readonly rateFields = new RateFields();
  readonly form = new FormGroup({
    currency: filled('', currencyCode),
    rates: this.rateFields.record,
    lines: new FormRecord<FormGroup<LineControls>>({}),
    remarks: filled('', Validators.maxLength(MAX_COMPARISON_REMARKS)),
  });

  private readonly changed = toSignal(this.form.events);

  /** Something was decided and is not saved. */
  readonly dirty = computed(() => {
    this.changed();
    return this.form.dirty;
  });

  /** What is decided about each item now, by its key. */
  private readonly lines = computed(() => {
    this.changed();
    return this.form.controls.lines.getRawValue();
  });

  /** Where the rate of each currency is from, by the currency. */
  readonly rateSources = computed<Readonly<Record<string, RateSource>>>(() => {
    this.changed();
    return this.rateFields.sources();
  });

  constructor() {
    const { currency } = this.form.controls;
    inCapitals(currency);
    let held = '';
    currency.valueChanges.subscribe(() => {
      if (currency.value !== held) {
        held = currency.value;
        this.rateFields.forget();
      }
    });
  }

  // --- in step with the server ----------------------------------------------------------------------------------------------------------

  /** Makes what is saved what the form holds. */
  fill({ figures, remarks }: Pick<ComparisonDetail, 'figures' | 'remarks'>): void {
    const { currency, lines } = this.form.controls;
    this.rateFields.clear();
    keepInStep(lines, new Map<string, ComparisonItem>(), lineGroup);
    currency.setValue(figures.currency ?? '');
    this.form.controls.remarks.setValue(remarks ?? '');
    this.follow(figures);
    this.form.markAsPristine();
    this.form.markAsUntouched();
  }

  /**
   * Keeps the form in step with what was worked out: a currency that a supplier has started to quote in since has a rate of its own, an item that a supplier's revision asks for is there, and a
   * rate the person has not touched is the one that was used. What the person decided stays.
   */
  follow(figures: ComparisonFigures): void {
    this.rateFields.follow(figures.rates);
    keepInStep(this.form.controls.lines, new Map(figures.items.map((item) => [item.key, item])), lineGroup);
    this.form.updateValueAndValidity();
  }

  // --- what a person decides --------------------------------------------------------------------------------------------------------------

  /** What is on for an item. Nothing is while it is still to be decided. */
  answerOf(item: ComparisonItem): ComparisonAnswer | null {
    const { choice, supplierId } = this.lines()[item.key] ?? { choice: item.choice, supplierId: item.chosenSupplierId };
    switch (choice) {
      case 'supplier':
        return supplierId;
      case 'not_quoted':
      case 'left_out':
        return choice;
      default:
        return item.lowestSupplierId ?? (item.outcome === 'not_quoted' ? 'not_quoted' : null);
    }
  }

  /**
   * Chooses for an item. Choosing the supplier that has the lowest price is leaving it to the lowest price: if another supplier gives a lower one before the comparison is completed, that one is
   * selected, as it would have been had nobody touched the item.
   */
  choose(item: ComparisonItem, answer: ComparisonAnswer): void {
    const line = this.lineOf(item);
    if (line === undefined || answer === this.answerOf(item)) {
      return;
    }

    const supplier = typeof answer === 'number' && answer !== item.lowestSupplierId ? answer : null;
    this.decide(line, { choice: typeof answer === 'string' ? answer : supplier === null ? 'lowest' : 'supplier', supplierId: supplier });
  }

  /** The field for why, beside whatever a person has chosen themselves. None while the lowest price is selected: there is nothing to explain. */
  reasonOf(item: ComparisonItem): FormControl<string> | null {
    return (this.lines()[item.key]?.choice ?? 'lowest') === 'lowest' ? null : (this.lineOf(item)?.controls.reason ?? null);
  }

  changeQuantity(item: ComparisonItem, quantity: number, unitId: number | null): void {
    const line = this.lineOf(item);
    if (line !== undefined && (line.controls.quantity.value !== quantity || line.controls.unitId.value !== unitId)) {
      this.decide(line, { quantity, unitId });
    }
  }

  /** Takes the day's rate for every currency the source knows, whatever was typed. False when it knows none. */
  useTodaysRates(rates: readonly ExchangeRate[]): boolean {
    return this.rateFields.useTodays(rates);
  }

  // --- what is sent -----------------------------------------------------------------------------------------------------------------------

  /** Another one as soon as anything is decided that the figures depend on; null while the currency or a rate cannot be read, because nothing can be worked out with it. */
  readonly asked = computed(() => {
    this.changed();
    const { currency, rates } = this.form.controls;
    return currency.valid && rates.valid ? JSON.stringify(this.question()) : null;
  });

  /** What is sent to be worked out: everything but the remarks, which no figure depends on. */
  question(): ComparisonInput {
    return { ...this.input(), remarks: null };
  }

  /** What is decided and not saved, as the server takes it. A rate and an item that nobody touched are left out, and stay as they are. */
  input(): ComparisonInput {
    const { currency, lines, remarks } = this.form.controls;
    return {
      currency: textOrNull(currency.value),
      rates: this.rateFields.input(),
      remarks: textOrNull(remarks.value),
      lines: Object.entries(lines.controls)
        .filter(([, line]) => line.dirty)
        .map(([key, line]) => {
          const { reason, ...decided } = line.getRawValue();
          return { key, ...decided, reason: decided.choice === 'lowest' ? null : textOrNull(reason) };
        }),
    };
  }

  /**
   * Puts what is decided about an item into its line. The line is marked as touched by the person first, as a field does that is typed in: only such lines are sent, and it is the new value that the
   * form tells of (a second line that is marked changes nothing the form would say).
   */
  private decide(line: FormGroup<LineControls>, decided: Partial<LineValue>): void {
    line.markAsDirty();
    line.patchValue(decided);
  }

  private lineOf(item: ComparisonItem): FormGroup<LineControls> | undefined {
    return this.form.controls.lines.controls[item.key];
  }
}

/**
 * The words of the server about what was sent, put where the form finds them: "rates[0].rate" is the field of the currency that was sent first, "lines[2].reason" the reason of the item that was
 * sent third. What has no field of its own is a sentence with the number of the item.
 */
export function placeRefusals(
  errors: Readonly<Record<string, readonly string[]>>,
  sent: ComparisonInput,
  items: readonly ComparisonItem[],
): Readonly<Record<string, readonly string[]>> {
  const placed: Record<string, readonly string[]> = {};
  const add = (place: string, messages: readonly string[]): void => {
    placed[place] = [...(placed[place] ?? []), ...messages];
  };
  for (const [name, messages] of Object.entries(errors)) {
    const [, list, position, field] = /^(rates|lines)\[(\d+)\]\.(\w+)$/i.exec(name) ?? [];
    const rate = list?.toLowerCase() === 'rates' ? sent.rates[Number(position)] : undefined;
    const line = list?.toLowerCase() === 'lines' ? sent.lines[Number(position)] : undefined;
    if (rate !== undefined) {
      add(`rates.${rate.currency}.text`, messages);
    } else if (line !== undefined && field === 'reason') {
      add(`lines.${line.key}.reason`, messages);
    } else if (line !== undefined) {
      const which = `Item ${items.find((item) => item.key === line.key)?.number ?? line.key}`;
      add(which, messages.map((message) => `${which}: ${message}`));
    } else {
      add(name === 'lines' ? 'The items' : name === 'rates' ? 'The exchange rates' : name, messages);
    }
  }
  return placed;
}
