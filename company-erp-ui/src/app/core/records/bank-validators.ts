import type { AbstractControl, ValidationErrors, ValidatorFn } from '@angular/forms';

// The same rules as the server's (Administration.Domain/Operations/BankFormats.cs), so that a mistyped number is pointed out before Save.

/** The length of an IBAN by country. Another country's is judged by its check digits and a length of 15 to 34. */
const IBAN_LENGTHS: Readonly<Record<string, number>> = {
  AD: 24, AE: 23, AL: 28, AT: 20, AZ: 28, BA: 20, BE: 16, BG: 22, BH: 22, BR: 29, BY: 28, CH: 21, CR: 22, CY: 28, CZ: 24, DE: 22,
  DK: 18, DO: 28, EE: 20, EG: 29, ES: 24, FI: 18, FO: 18, FR: 27, GB: 22, GE: 22, GI: 23, GL: 18, GR: 27, GT: 28, HR: 21, HU: 28,
  IE: 22, IL: 23, IQ: 23, IS: 26, IT: 27, JO: 30, KW: 30, KZ: 20, LB: 28, LC: 32, LI: 21, LT: 20, LU: 20, LV: 21, MC: 27, MD: 24,
  ME: 22, MK: 19, MR: 27, MT: 31, MU: 30, NL: 18, NO: 15, PK: 24, PL: 28, PS: 29, PT: 25, QA: 29, RO: 24, RS: 22, SA: 24, SC: 31,
  SE: 24, SI: 19, SK: 24, SM: 27, TN: 24, TR: 26, UA: 29, VA: 22, VG: 24, XK: 20,
};

/** Without spaces and in capitals: how an IBAN or a SWIFT code is stored. */
export const compactBankNumber = (value: string): string => value.replace(/\s+/g, '').toUpperCase();

/** An IBAN as people read it, in groups of four. */
export const groupedIban = (value: string): string => compactBankNumber(value).replace(/(.{4})(?=.)/g, '$1 ');

export function isIban(value: string): boolean {
  const iban = compactBankNumber(value);
  if (!/^[A-Z]{2}\d{2}[A-Z0-9]{11,30}$/.test(iban)) {
    return false;
  }

  const length = IBAN_LENGTHS[iban.slice(0, 2)];
  if (length !== undefined && iban.length !== length) {
    return false;
  }

  // The first four characters go to the end, letters count from 10 (A) to 35 (Z), and the number must leave 1 when divided by 97.
  let remainder = 0;
  for (const character of iban.slice(4) + iban.slice(0, 4)) {
    const digits = parseInt(character, 36);
    remainder = (remainder * (digits > 9 ? 100 : 10) + digits) % 97;
  }
  return remainder === 1;
}

export const isSwiftCode = (value: string): boolean => /^[A-Z]{6}[A-Z0-9]{2}([A-Z0-9]{3})?$/.test(compactBankNumber(value));

const judged =
  (name: string, ok: (value: string) => boolean): ValidatorFn =>
  (control: AbstractControl): ValidationErrors | null => {
    const text = typeof control.value === 'string' ? control.value.trim() : '';
    return text === '' || ok(text) ? null : { [name]: true };
  };

/** Empty, or an IBAN whose length and check digits are right. */
export const iban: ValidatorFn = judged('iban', isIban);

/** Empty, or a SWIFT code of 8 or 11 characters. */
export const swiftCode: ValidatorFn = judged('swiftCode', isSwiftCode);
