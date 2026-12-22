import { computed, signal, type Signal } from '@angular/core';
import { FormControl, FormGroup, Validators, type AbstractControl, type ValidationErrors, type ValidatorFn } from '@angular/forms';
import { textOrNull } from '@erp/core/records';
import type { ValidationMessages } from '@erp/ui';
import {
  MAX_COUNTRY,
  MAX_DELIVERY_DAYS,
  MAX_MANUFACTURER,
  MAX_PART_NUMBER,
  MAX_REMARKS,
  amountOf,
  parseDays,
  parsePrice,
  parseQuantity,
  totalsOf,
  type QuotationAnswerInput,
  type QuotationLine,
  type QuotationTotal,
} from './quotation-models';

/**
 * What a supplier answers about one item, as a person types it: every answer is the text in its field until it is sent, so that "1,250.50" stays as it was typed and what is not a
 * number is said beside it.
 */
export interface AnswerControls {
  readonly unitPrice: FormControl<string>;
  readonly currency: FormControl<string>;
  readonly deliveryDays: FormControl<string>;
  readonly countryOfOrigin: FormControl<string>;
  readonly offeredManufacturer: FormControl<string>;
  readonly offeredPartNumber: FormControl<string>;
  readonly remarks: FormControl<string>;
}

export type AnswerGroup = FormGroup<AnswerControls>;

/** The same answers as plain text, which is what the window with all the answers of one item is opened with and closes with. */
export type AnswerTexts = Readonly<Record<keyof AnswerControls, string>>;

/** One item of the table: what was asked, the fields of what is answered, and what the price comes to as it is typed. */
export interface AnswerRow {
  readonly line: QuotationLine;
  readonly answers: AnswerGroup;
  readonly priced: Signal<{ readonly price: number | null; readonly currency: string | null }>;
}

const typed = (control: AbstractControl): string => (typeof control.value === 'string' ? control.value.trim() : '');

/** Digits, at most four decimals, a comma for every thousand or none. */
export const price: ValidatorFn = (control): ValidationErrors | null => (typed(control) === '' || parsePrice(typed(control)) !== null ? null : { price: true });

/** A whole number of days. */
export const deliveryDays: ValidatorFn = (control): ValidationErrors | null => (typed(control) === '' || parseDays(typed(control)) !== null ? null : { deliveryDays: true });

/** Three letters, whatever their case: the server keeps them in capitals. */
export const currencyCode: ValidatorFn = (control): ValidationErrors | null => (typed(control) === '' || /^[A-Za-z]{3}$/.test(typed(control)) ? null : { currency: true });

/** A quantity is a number with at most three decimals, above zero. */
export const quantity: ValidatorFn = (control): ValidationErrors | null => (typed(control) === '' || parseQuantity(typed(control)) !== null ? null : { quantity: true });

/** The words for what can be wrong with a number that is typed here. */
export const QUOTATION_MESSAGES: ValidationMessages = {
  price: () => 'Enter a price such as 1250.50, with at most four decimals.',
  deliveryDays: () => `Enter whole days, from 0 to ${MAX_DELIVERY_DAYS}.`,
  currency: () => 'Three letters, such as USD.',
  quantity: () => 'Enter a number above zero with at most three decimals, such as 12.5.',
};

/** Writes a currency in capitals whatever is typed. */
export function inCapitals(control: FormControl<string>): void {
  control.valueChanges.subscribe((code) => {
    const capitals = code.toUpperCase();
    if (capitals !== code) {
      control.setValue(capitals, { emitEvent: false });
    }
  });
}

const text = (value: string | null, ...validators: ValidatorFn[]) => new FormControl(value ?? '', { nonNullable: true, validators });

const numberText = (value: number | null): string => (value === null ? '' : String(value));

export const answerTextsOf = (line: QuotationLine): AnswerTexts => ({
  unitPrice: numberText(line.unitPrice),
  currency: line.currency ?? '',
  deliveryDays: numberText(line.deliveryDays),
  countryOfOrigin: line.countryOfOrigin ?? '',
  offeredManufacturer: line.offeredManufacturer ?? '',
  offeredPartNumber: line.offeredPartNumber ?? '',
  remarks: line.remarks ?? '',
});

/**
 * The fields of one item's answers. `asked` is the currency the supplier was asked to quote in: it is put beside a price that is typed while the currency is empty, where the person sees
 * it and can change it.
 */
export function answerGroup(texts: AnswerTexts, asked: string | null): AnswerGroup {
  const group: AnswerGroup = new FormGroup<AnswerControls>({
    unitPrice: text(texts.unitPrice, price),
    currency: text(texts.currency, currencyCode),
    deliveryDays: text(texts.deliveryDays, deliveryDays),
    countryOfOrigin: text(texts.countryOfOrigin, Validators.maxLength(MAX_COUNTRY)),
    offeredManufacturer: text(texts.offeredManufacturer, Validators.maxLength(MAX_MANUFACTURER)),
    offeredPartNumber: text(texts.offeredPartNumber, Validators.maxLength(MAX_PART_NUMBER)),
    remarks: text(texts.remarks, Validators.maxLength(MAX_REMARKS)),
  });

  const { unitPrice, currency } = group.controls;
  inCapitals(currency);
  let priced = texts.unitPrice.trim() !== '';
  unitPrice.valueChanges.subscribe((value) => {
    const now = value.trim() !== '';
    if (now && !priced && asked !== null && currency.value.trim() === '') {
      currency.setValue(asked);
    }
    priced = now;
  });
  return group;
}

export function answerRow(line: QuotationLine, asked: string | null): AnswerRow {
  const answers = answerGroup(answerTextsOf(line), asked);
  const { unitPrice, currency } = answers.controls;
  const read = () => ({ price: parsePrice(unitPrice.value), currency: textOrNull(currency.value)?.toUpperCase() ?? null });
  const priced = signal(read(), { equal: (one, other) => one.price === other.price && one.currency === other.currency });
  // The group's own event, and not the two fields': a field that is put into capitals says so to nobody.
  answers.valueChanges.subscribe(() => priced.set(read()));
  return { line, answers, priced: priced.asReadonly() };
}

/** What one item comes to as it is typed; null while it has no price. */
export function rowAmount(row: AnswerRow): number | null {
  const { price: unitPrice } = row.priced();
  return unitPrice === null ? null : amountOf(unitPrice, row.line.quantity);
}

/** What everything typed so far comes to, by currency. */
export const typedTotals = (rows: Signal<readonly AnswerRow[]>): Signal<readonly QuotationTotal[]> =>
  computed(() => totalsOf(rows().map((row) => ({ ...row.priced(), quantity: row.line.quantity }))));

export const pricedCount = (rows: readonly AnswerRow[]): number => rows.filter((row) => row.priced().price !== null).length;

/** What is sent of one item's answers. A currency with no price says nothing, and is not sent. */
export function answersOf(group: AnswerGroup): Omit<QuotationAnswerInput, 'number' | 'rfqLineId'> {
  const value = group.getRawValue();
  const unitPrice = parsePrice(value.unitPrice);
  return {
    unitPrice,
    currency: unitPrice === null ? null : (textOrNull(value.currency)?.toUpperCase() ?? null),
    deliveryDays: parseDays(value.deliveryDays),
    countryOfOrigin: textOrNull(value.countryOfOrigin),
    offeredManufacturer: textOrNull(value.offeredManufacturer),
    offeredPartNumber: textOrNull(value.offeredPartNumber),
    remarks: textOrNull(value.remarks),
  };
}
