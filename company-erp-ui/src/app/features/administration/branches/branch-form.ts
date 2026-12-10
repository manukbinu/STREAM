import { Component, computed, inject } from '@angular/core';
import { FormControl, FormGroup, ReactiveFormsModule, Validators } from '@angular/forms';
import { CountryDirectory, WorkingContextStore } from '@erp/core';
import { Checkbox, FormModal, FormSection, PERMISSION_CHECKER, Select, TextInput, injectRecordModal, type FormSaveResult } from '@erp/ui';
import { saveRecord, textOrNull } from '../data/save-result';
import { requiredText, trimmed } from '../data/validators';
import { ADMINISTRATION_PERMISSIONS } from '../permissions';
import { BranchesApi } from './branches-api';
import type { BranchDetail, BranchInput } from './branch-models';

const CODE_PATTERN = /^[A-Za-z0-9_-]+$/;

const text = (max: number) => new FormControl('', { nonNullable: true, validators: [Validators.maxLength(max)] });

/**
 * A branch of the company the person is working in, opened in the record modal (docs/adr/0015). The company is not a field: a branch is added
 * to the company in the header, and the server takes it from there, never from this form.
 */
@Component({
  selector: 'erp-branch-form',
  imports: [ReactiveFormsModule, Checkbox, FormModal, FormSection, Select, TextInput],
  templateUrl: './branch-form.html',
})
export class BranchForm {
  private readonly api = inject(BranchesApi);
  private readonly permissions = inject(PERMISSION_CHECKER);
  private readonly workingContext = inject(WorkingContextStore);
  protected readonly context = injectRecordModal<BranchDetail, BranchDetail>();

  private readonly directory = inject(CountryDirectory);
  protected readonly countries = computed(() => this.directory.options(this.context.record?.countryCode));
  protected readonly canEdit = computed(() => this.permissions.can(ADMINISTRATION_PERMISSIONS.branch.edit));
  protected readonly companyName = computed(() => this.workingContext.company()?.name ?? null);
  protected readonly successMessage = this.context.mode === 'create' ? 'Branch added.' : 'Branch saved.';

  protected readonly form = new FormGroup({
    code: new FormControl('', { nonNullable: true, validators: [requiredText, Validators.maxLength(30), trimmed(Validators.pattern(CODE_PATTERN))] }),
    name: new FormControl('', { nonNullable: true, validators: [requiredText, Validators.maxLength(200)] }),
    email: new FormControl('', { nonNullable: true, validators: [Validators.maxLength(254), trimmed(Validators.email)] }),
    phone: text(40),
    addressLine1: text(200),
    addressLine2: text(200),
    city: text(100),
    state: text(100),
    postalCode: text(20),
    countryCode: new FormControl<string | null>(null),
    isActive: new FormControl(true, { nonNullable: true }),
  });

  constructor() {
    this.directory.reload();
    const branch = this.context.record;
    if (branch !== null) {
      this.form.patchValue({
        code: branch.code,
        name: branch.name,
        email: branch.email ?? '',
        phone: branch.phone ?? '',
        addressLine1: branch.addressLine1 ?? '',
        addressLine2: branch.addressLine2 ?? '',
        city: branch.city ?? '',
        state: branch.state ?? '',
        postalCode: branch.postalCode ?? '',
        countryCode: branch.countryCode,
        isActive: branch.isActive,
      });
    }
  }

  protected readonly save = (value: ReturnType<typeof this.form.getRawValue>): Promise<FormSaveResult<BranchDetail>> => {
    const input: BranchInput = {
      code: value.code.trim(),
      name: value.name.trim(),
      email: textOrNull(value.email),
      phone: textOrNull(value.phone),
      addressLine1: textOrNull(value.addressLine1),
      addressLine2: textOrNull(value.addressLine2),
      city: textOrNull(value.city),
      state: textOrNull(value.state),
      postalCode: textOrNull(value.postalCode),
      countryCode: value.countryCode,
      isActive: value.isActive,
    };

    const branch = this.context.record;
    return saveRecord(branch === null ? this.api.create(input) : this.api.update(branch.id, { ...input, version: branch.version }), {
      'branch.code_taken': 'code',
    });
  };
}
