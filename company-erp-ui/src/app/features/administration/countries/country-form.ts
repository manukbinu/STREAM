import { Component, computed, effect, inject } from '@angular/core';
import { toSignal } from '@angular/core/rxjs-interop';
import { FormControl, FormGroup, ReactiveFormsModule, Validators } from '@angular/forms';
import { Checkbox, FormModal, FormSection, PERMISSION_CHECKER, TextInput, injectRecordModal, type FormSaveResult } from '@erp/ui';
import { saveRecord, textOrNull } from '../data/save-result';
import { requiredText, trimmed } from '../data/validators';
import { ADMINISTRATION_PERMISSIONS } from '../permissions';
import { CountriesApi } from './countries-api';
import type { Country, CountryInput } from './country-models';
import { CurrencyRates } from './currency-rates';

const TWO_LETTERS = /^[A-Za-z]{2}$/;
const THREE_LETTERS = /^[A-Za-z]{3}$/;
const DIALING_CODE = /^\+[0-9][0-9 -]*$/;

/**
 * A country, opened in the record modal (docs/adr/0015): its name and codes, and whether the dropdowns offer it. The two-letter code is
 * what companies and branches keep, so it is typed once and not changed.
 */
@Component({
  selector: 'erp-country-form',
  imports: [ReactiveFormsModule, Checkbox, FormModal, FormSection, TextInput],
  templateUrl: './country-form.html',
})
export class CountryForm {
  private readonly api = inject(CountriesApi);
  private readonly permissions = inject(PERMISSION_CHECKER);
  private readonly rates = inject(CurrencyRates);
  protected readonly context = injectRecordModal<Country, Country>();

  protected readonly canEdit = computed(() => this.permissions.can(ADMINISTRATION_PERMISSIONS.country.edit));
  protected readonly successMessage = this.context.mode === 'create' ? 'Country added.' : 'Country saved.';

  protected readonly form = new FormGroup({
    name: new FormControl('', { nonNullable: true, validators: [requiredText, Validators.maxLength(100)] }),
    code: new FormControl('', { nonNullable: true, validators: [requiredText, trimmed(Validators.pattern(TWO_LETTERS))] }),
    alpha3Code: new FormControl('', { nonNullable: true, validators: [trimmed(Validators.pattern(THREE_LETTERS))] }),
    dialingCode: new FormControl('', { nonNullable: true, validators: [Validators.maxLength(10), trimmed(Validators.pattern(DIALING_CODE))] }),
    currencyCode: new FormControl('', { nonNullable: true, validators: [trimmed(Validators.pattern(THREE_LETTERS))] }),
    isActive: new FormControl(true, { nonNullable: true }),
  });

  /** Shown, never saved: it is not part of the form, so it does not count as a change. */
  protected readonly currentRate = new FormControl('', { nonNullable: true });
  private readonly currencyCode = toSignal(this.form.controls.currencyCode.valueChanges);

  constructor() {
    effect(() => {
      const code = this.currencyCode() ?? this.form.controls.currencyCode.value;
      this.currentRate.setValue(this.rates.inAed(code) || '—');
    });

    const country = this.context.record;
    if (country !== null) {
      this.form.patchValue({
        name: country.name,
        code: country.code,
        alpha3Code: country.alpha3Code ?? '',
        dialingCode: country.dialingCode ?? '',
        currencyCode: country.currencyCode ?? '',
        isActive: country.isActive,
      });
    }
  }

  protected readonly save = (value: ReturnType<typeof this.form.getRawValue>): Promise<FormSaveResult<Country>> => {
    const input: CountryInput = {
      code: value.code.trim().toUpperCase(),
      name: value.name.trim(),
      alpha3Code: textOrNull(value.alpha3Code),
      dialingCode: textOrNull(value.dialingCode),
      currencyCode: textOrNull(value.currencyCode),
      isActive: value.isActive,
    };

    const country = this.context.record;
    return saveRecord(country === null ? this.api.create(input) : this.api.update(country.id, { ...input, version: country.version }), {
      'country.code_taken': 'code',
      'country.code_fixed': 'code',
      'country.name_taken': 'name',
    });
  };
}
