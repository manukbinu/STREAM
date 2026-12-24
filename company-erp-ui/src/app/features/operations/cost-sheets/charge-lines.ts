import { FormArray, FormControl, FormGroup, Validators, type AbstractControl, type ValidationErrors, type ValidatorFn } from '@angular/forms';
import { textOrNull } from '@erp/core/records';
import type { ValidationMessages } from '@erp/ui';
import { filled } from '../record-parts/form-parts';
import { inCapitals } from '../supplier-quotations/quotation-answers';
import { MAX_CHARGE_DESCRIPTION, MAX_PERCENT, parseAmount, parsePercent, type ChargeBasis, type CostChargeInput } from './cost-sheet-models';

/** The controls of one charge as a person puts it in. The amount, or the percentage, is the text in its field until it is sent, so that what is typed stays as it was typed. */
export interface ChargeControls {
  readonly chargeTypeId: FormControl<number | null>;
  readonly description: FormControl<string>;
  readonly basis: FormControl<ChargeBasis>;
  readonly value: FormControl<string>;
  /** The currency of an amount. A percentage has none; what stands here then is kept, in case the person goes back to an amount. */
  readonly currency: FormControl<string>;
}

export type ChargeLine = FormGroup<ChargeControls>;

/** The charges for the whole RFQ, or for one item: a line for each, in the order they are drawn. */
export type ChargeLines = FormArray<ChargeLine>;

type ChargeValue = ReturnType<ChargeLine['getRawValue']>;

const text = (control: AbstractControl | null | undefined): string => (typeof control?.value === 'string' ? control.value.trim() : '');

/** Nothing was put in: the person added the line and did not use it. (The currency stands there from the start, and says nothing.) */
const isUnused = (line: ChargeValue): boolean => line.chargeTypeId === null && line.description.trim() === '' && line.value.trim() === '';

/** What is wrong with a box of a line depends on the rest of the line, so it is read from there when the box is checked. A line that is not used has nothing wrong with it. */
const ofUsedLine =
  (check: (control: AbstractControl, line: ChargeLine) => ValidationErrors | null): ValidatorFn =>
  (control) => {
    const line = control.parent as ChargeLine | null;
    return line === null || isUnused(line.getRawValue()) ? null : check(control, line);
  };

// A select says the words that come with the error.
const typeNeeded = ofUsedLine((control) => (control.value === null ? { chargeType: 'Choose the type.' } : null));

const valueNeeded = ofUsedLine((control, line) => {
  const typed = text(control);
  return line.controls.basis.value === 'percentage'
    ? typed === ''
      ? { percentageNeeded: true }
      : parsePercent(typed) === null
        ? { percentage: true }
        : null
    : typed === ''
      ? { chargeAmountNeeded: true }
      : parseAmount(typed) === null
        ? { chargeAmount: true }
        : null;
});

const currencyNeeded = ofUsedLine((control, line) => (line.controls.basis.value === 'percentage' || /^[A-Za-z]{3}$/.test(text(control)) ? null : { currency: true }));

/** The words for what can be wrong with a charge, and with a percentage wherever it is typed. */
export const CHARGE_MESSAGES: ValidationMessages = {
  chargeAmountNeeded: () => 'Enter the amount.',
  chargeAmount: () => 'Enter an amount such as 1250.50.',
  percentageNeeded: () => 'Enter the percentage.',
  percentage: () => `Enter a percentage from 0 to ${MAX_PERCENT}, such as 7.5.`,
  currency: () => 'Three letters, such as USD.',
};

/** What a control says of its own value, without what the server said of it. */
function own(errors: ValidationErrors | null): string {
  return JSON.stringify(Object.keys(errors ?? {}).filter((key) => key !== 'server'));
}

/** Checks a box again when what is said of it would be another now that the rest of its line is: a type that is chosen makes the amount be asked for. */
function recheck(control: AbstractControl): void {
  if (own(control.validator?.(control) ?? null) !== own(control.errors)) {
    control.updateValueAndValidity();
  }
}

/** A line of the table, with what it starts with: nothing but the currency, for one the person has just added. */
export function chargeLine(value: Partial<ChargeValue> = {}): ChargeLine {
  const line: ChargeLine = new FormGroup({
    chargeTypeId: new FormControl<number | null>(value.chargeTypeId ?? null, { validators: [typeNeeded] }),
    description: filled(value.description ?? '', Validators.maxLength(MAX_CHARGE_DESCRIPTION)),
    basis: filled<ChargeBasis>(value.basis ?? 'amount'),
    value: filled(value.value ?? '', valueNeeded),
    currency: filled(value.currency ?? '', currencyNeeded),
  });
  const { chargeTypeId, value: amount, currency } = line.controls;
  inCapitals(currency);
  // They were checked before they had a line to be checked with.
  [chargeTypeId, amount, currency].forEach(recheck);
  line.valueChanges.subscribe(() => [chargeTypeId, amount, currency].forEach(recheck));
  return line;
}

/** Digits as they are typed, whatever the size of the number: "1250.5", never "1.2505e3". */
const digits = (value: number): string => new Intl.NumberFormat('en-US', { useGrouping: false, maximumFractionDigits: 3 }).format(value);

/** The same line, holding a charge that is there already. */
export const lineOfCharge = (charge: CostChargeInput, currency: string | null): ChargeLine =>
  chargeLine({
    chargeTypeId: charge.chargeTypeId,
    description: charge.description ?? '',
    basis: charge.basis,
    value: digits(charge.value),
    currency: charge.currency ?? currency ?? '',
  });

/** Whether a line says all that is needed to reckon with it. */
function readLine(line: ChargeLine): CostChargeInput | null {
  const { chargeTypeId, description, basis, value, currency } = line.getRawValue();
  const read = basis === 'percentage' ? parsePercent(value) : parseAmount(value);
  const code = currency.trim().toUpperCase();
  return chargeTypeId === null || read === null || (basis === 'amount' && !/^[A-Z]{3}$/.test(code))
    ? null
    : { chargeTypeId, description: textOrNull(description), basis, value: read, currency: basis === 'amount' ? code : null };
}

/** The charges that are sent, and the line of the table each is on: the server counts the ones it was sent, and one it complains of may be some lines further down. */
export interface SentCharges {
  readonly inputs: readonly CostChargeInput[];
  readonly lines: readonly ChargeLine[];
}

/**
 * What the lines come to as charges, in the order they are drawn. A line that is not used is left out; so is one that is still being filled in, which counts for nothing until it says what it is and
 * how much (a sheet with such a line cannot be saved: what is missing is said beside it).
 */
export function chargesOf(lines: ChargeLines): SentCharges {
  const read = lines.controls.flatMap((line) => {
    const charge = readLine(line);
    return charge === null ? [] : [{ line, charge }];
  });
  return { inputs: read.map(({ charge }) => charge), lines: read.map(({ line }) => line) };
}
