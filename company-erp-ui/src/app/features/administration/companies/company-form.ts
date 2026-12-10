import { Component, computed, inject } from '@angular/core';
import { FormControl, FormGroup, ReactiveFormsModule, Validators } from '@angular/forms';
import { CountryDirectory } from '@erp/core';
import { Checkbox, FormModal, FormSection, PERMISSION_CHECKER, Select, TextInput, injectRecordModal, type FormSaveResult } from '@erp/ui';
import { saveRecord, textOrNull } from '../data/save-result';
import { timeZoneOptions } from '../data/time-zones';
import { requiredText, trimmed } from '../data/validators';
import { ADMINISTRATION_PERMISSIONS } from '../permissions';
import { CompaniesApi } from './companies-api';
import type { CompanyDetail, CompanyInput } from './company-models';

/** Letters, digits, hyphen and underscore: what the server accepts for a company's code. */
const CODE_PATTERN = /^[A-Za-z0-9_-]+$/;
const WEBSITE_PATTERN = /^https?:\/\/\S+$/i;

const text = (max: number) => new FormControl('', { nonNullable: true, validators: [Validators.maxLength(max)] });

/**
 * A company: opened in the record modal to add, change or look at one (docs/adr/0015). The identity (code and name), how to reach it, where
 * it is, the country and time zone it works in, and whether it is on.
 *
 * The time zone says what "today" is for the company; until one is set the company works in UTC.
 */
@Component({
  selector: 'erp-company-form',
  imports: [ReactiveFormsModule, Checkbox, FormModal, FormSection, Select, TextInput],
  templateUrl: './company-form.html',
})
export class CompanyForm {
  private readonly api = inject(CompaniesApi);
  private readonly permissions = inject(PERMISSION_CHECKER);
  protected readonly context = injectRecordModal<CompanyDetail, CompanyDetail>();

  private readonly directory = inject(CountryDirectory);
  protected readonly countries = computed(() => this.directory.options(this.context.record?.countryCode));
  protected readonly timeZones = timeZoneOptions();
  protected readonly canEdit = computed(() => this.permissions.can(ADMINISTRATION_PERMISSIONS.company.edit));
  protected readonly successMessage = this.context.mode === 'create' ? 'Company added.' : 'Company saved.';

  protected readonly form = new FormGroup({
    code: new FormControl('', { nonNullable: true, validators: [requiredText, Validators.maxLength(30), trimmed(Validators.pattern(CODE_PATTERN))] }),
    name: new FormControl('', { nonNullable: true, validators: [requiredText, Validators.maxLength(200)] }),
    legalName: text(200),
    registrationNumber: text(50),
    taxNumber: text(50),
    email: new FormControl('', { nonNullable: true, validators: [Validators.maxLength(254), trimmed(Validators.email)] }),
    phone: text(40),
    website: new FormControl('', { nonNullable: true, validators: [Validators.maxLength(200), trimmed(Validators.pattern(WEBSITE_PATTERN))] }),
    addressLine1: text(200),
    addressLine2: text(200),
    city: text(100),
    state: text(100),
    postalCode: text(20),
    countryCode: new FormControl<string | null>(null),
    timeZone: new FormControl<string | null>(null),
    isActive: new FormControl(true, { nonNullable: true }),
  });

  constructor() {
    this.directory.reload();
    const company = this.context.record;
    if (company !== null) {
      this.form.patchValue({
        code: company.code,
        name: company.name,
        legalName: company.legalName ?? '',
        registrationNumber: company.registrationNumber ?? '',
        taxNumber: company.taxNumber ?? '',
        email: company.email ?? '',
        phone: company.phone ?? '',
        website: company.website ?? '',
        addressLine1: company.addressLine1 ?? '',
        addressLine2: company.addressLine2 ?? '',
        city: company.city ?? '',
        state: company.state ?? '',
        postalCode: company.postalCode ?? '',
        countryCode: company.countryCode,
        timeZone: company.timeZone,
        isActive: company.isActive,
      });
    }
  }

  protected readonly save = (value: ReturnType<typeof this.form.getRawValue>): Promise<FormSaveResult<CompanyDetail>> => {
    const input: CompanyInput = {
      code: value.code.trim(),
      name: value.name.trim(),
      legalName: textOrNull(value.legalName),
      registrationNumber: textOrNull(value.registrationNumber),
      taxNumber: textOrNull(value.taxNumber),
      email: textOrNull(value.email),
      phone: textOrNull(value.phone),
      website: textOrNull(value.website),
      addressLine1: textOrNull(value.addressLine1),
      addressLine2: textOrNull(value.addressLine2),
      city: textOrNull(value.city),
      state: textOrNull(value.state),
      postalCode: textOrNull(value.postalCode),
      countryCode: value.countryCode,
      timeZone: value.timeZone,
      isActive: value.isActive,
    };

    const company = this.context.record;
    return saveRecord(company === null ? this.api.create(input) : this.api.update(company.id, { ...input, version: company.version }), {
      'company.code_taken': 'code',
    });
  };
}
