import { Component, computed, effect, inject } from '@angular/core';
import { toSignal } from '@angular/core/rxjs-interop';
import { FormControl, FormGroup, ReactiveFormsModule, Validators, type AbstractControl, type ValidationErrors } from '@angular/forms';
import { CountryDirectory, EmirateDirectory } from '@erp/core';
import { compactBankNumber, groupedIban, iban, requiredText, swiftCode, textOrNull } from '@erp/core/records';
import { Checkbox, FormGrid, FormModal, FormSpan, Select, TextInput, Textarea, injectModal, provideValidationMessages, type FormSaveResult } from '@erp/ui';
import type { BankAccount } from './supplier-models';

/** What the dialog is opened with: the account to change, or null for a new one, and whether it would be the supplier's only one. */
export interface BankAccountDialogData {
  readonly account: BankAccount | null;
  readonly onlyOne: boolean;
}

const EMIRATES = 'AE';

/** An account is paid by one number or the other. */
const numberOrIban = (group: AbstractControl): ValidationErrors | null =>
  `${group.get('accountNumber')?.value ?? ''}`.trim() || `${group.get('iban')?.value ?? ''}`.trim() ? null : { numberOrIban: true };

/** One row of the bank table. Its Save puts the account in the table; the supplier's own Save keeps it. */
@Component({
  selector: 'erp-bank-account-dialog',
  imports: [ReactiveFormsModule, Checkbox, FormGrid, FormModal, FormSpan, Select, TextInput, Textarea],
  providers: [
    provideValidationMessages({
      iban: () => 'This IBAN is not right. Check it against the bank’s own letter.',
      swiftCode: () => 'A SWIFT code is 8 or 11 letters and digits.',
      numberOrIban: () => 'Enter the account number or the IBAN.',
    }),
  ],
  template: `
    <erp-form-modal [form]="form" [save]="save">
      <erp-form-grid>
        <erp-text-input label="Account name" formControlName="accountName" required maxlength="200" />
        <erp-text-input label="Bank name" formControlName="bankName" required maxlength="200" />
        <erp-text-input label="Account number" formControlName="accountNumber" maxlength="50" autocomplete="off" />
        <erp-text-input label="IBAN number" formControlName="iban" maxlength="50" autocomplete="off" />
        <erp-text-input label="Bank branch" formControlName="bankBranch" maxlength="200" />
        <erp-text-input label="SWIFT code" formControlName="swiftCode" maxlength="20" autocomplete="off" />
        <erp-select label="Country" formControlName="countryCode" [options]="countryOptions()" searchable clearable />
        @if (inEmirates()) {
          <erp-select label="Emirate" formControlName="emirateCode" [options]="emirates.options()" clearable />
        }
        <erp-select label="Currency" formControlName="currencyCode" [options]="currencyOptions()" searchable clearable />
        <erp-textarea erpFormSpan="full" label="Bank address" formControlName="bankAddress" [rows]="2" [maxlength]="500" />
        <erp-checkbox erpFormSpan="full" label="Default account" formControlName="isDefault" />
      </erp-form-grid>
    </erp-form-modal>
  `,
})
export class BankAccountDialog {
  private readonly countries = inject(CountryDirectory);
  protected readonly emirates = inject(EmirateDirectory);
  private readonly data = injectModal<BankAccountDialogData>().data;
  private readonly account = this.data.account;

  protected readonly form = new FormGroup(
    {
      accountName: new FormControl(this.account?.accountName ?? '', { nonNullable: true, validators: [requiredText, Validators.maxLength(200)] }),
      bankName: new FormControl(this.account?.bankName ?? '', { nonNullable: true, validators: [requiredText, Validators.maxLength(200)] }),
      accountNumber: new FormControl(this.account?.accountNumber ?? '', { nonNullable: true, validators: [Validators.maxLength(50)] }),
      iban: new FormControl(this.account?.iban ? groupedIban(this.account.iban) : '', { nonNullable: true, validators: [iban] }),
      bankBranch: new FormControl(this.account?.bankBranch ?? '', { nonNullable: true, validators: [Validators.maxLength(200)] }),
      swiftCode: new FormControl(this.account?.swiftCode ?? '', { nonNullable: true, validators: [swiftCode] }),
      countryCode: new FormControl<string | null>(this.account === null ? EMIRATES : this.account.countryCode),
      emirateCode: new FormControl<string | null>(this.account?.emirateCode ?? null),
      currencyCode: new FormControl<string | null>(this.account?.currencyCode ?? null),
      bankAddress: new FormControl(this.account?.bankAddress ?? '', { nonNullable: true, validators: [Validators.maxLength(500)] }),
      isDefault: new FormControl(this.account?.isDefault ?? this.data.onlyOne, { nonNullable: true }),
    },
    { validators: [numberOrIban] },
  );

  private readonly countryChanged = toSignal(this.form.controls.countryCode.valueChanges);
  private readonly country = computed(() => {
    const changed = this.countryChanged();
    return changed === undefined ? this.form.controls.countryCode.value : changed;
  });
  protected readonly inEmirates = computed(() => this.country() === EMIRATES);
  protected readonly countryOptions = computed(() => this.countries.options(this.account?.countryCode ?? null));
  protected readonly currencyOptions = computed(() => this.countries.currencies(this.account?.currencyCode ?? null));

  constructor() {
    // A new account starts in the currency of the bank's country, and follows it until the person picks one.
    effect(() => {
      const suggested = this.countries.currencyOf(this.country());
      const currency = this.form.controls.currencyCode;
      if (this.account === null && currency.pristine) {
        currency.setValue(suggested || null);
      }
    });
  }

  protected readonly save = (value: ReturnType<typeof this.form.getRawValue>): Promise<FormSaveResult<BankAccount>> =>
    Promise.resolve({
      ok: true,
      value: {
        id: this.account?.id ?? null,
        accountName: value.accountName.trim(),
        accountNumber: textOrNull(value.accountNumber),
        iban: textOrNull(compactBankNumber(value.iban)),
        bankName: value.bankName.trim(),
        bankBranch: textOrNull(value.bankBranch),
        swiftCode: textOrNull(compactBankNumber(value.swiftCode)),
        currencyCode: value.currencyCode,
        countryCode: value.countryCode,
        emirateCode: value.countryCode === EMIRATES ? value.emirateCode : null,
        bankAddress: textOrNull(value.bankAddress),
        isDefault: value.isDefault,
      },
    });
}
