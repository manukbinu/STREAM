import { Component, computed, inject } from '@angular/core';
import { toSignal } from '@angular/core/rxjs-interop';
import { FormControl, FormGroup, ReactiveFormsModule, Validators } from '@angular/forms';
import { requiredText, saveRecord, textOrNull, trimmed } from '@erp/core/records';
import { FormModal, FormSection, FormSpan, MultiSelect, PERMISSION_CHECKER, Switch, TextInput, Textarea, injectRecordModal, type FormSaveResult, type SelectOption } from '@erp/ui';
import { catchError, of } from 'rxjs';
import { PROCUREMENT_PERMISSIONS } from '../permissions';
import type { GroupReference, ProductGroupOption } from '../product-groups/product-group-models';
import { ProductGroupsApi } from '../product-groups/product-groups-api';
import { groupLabel, type ProductCertificate } from './product-certificate-models';
import { ProductCertificatesApi } from './product-certificates-api';

/** Letters, digits, hyphens and underscores: what the code of a certificate may be, as the server judges it. */
const CERTIFICATE_CODE = /^[A-Za-z0-9_-]+$/;

/** What is offered, and what the certificate already names even if it is no longer offered. */
function offeredAndHeld(offered: readonly ProductGroupOption[], held: readonly GroupReference[]): readonly SelectOption<number>[] {
  const options = offered.map((group): SelectOption<number> => ({
    value: group.id,
    label: groupLabel(group),
    description: group.mainGroup === null ? undefined : groupLabel(group.mainGroup),
  }));
  const switchedOff = held.filter((group) => !offered.some((each) => each.id === group.id));
  return [...options, ...switchedOff.map((group) => ({ value: group.id, label: groupLabel(group), description: 'Switched off' }))];
}

/** A product certificate: its code, its name, what it certifies, the groups of products it is for, the company's own remarks and whether it is in use. */
@Component({
  selector: 'erp-product-certificate-form',
  imports: [ReactiveFormsModule, FormModal, FormSection, FormSpan, MultiSelect, Switch, TextInput, Textarea],
  templateUrl: './product-certificate-form.html',
})
export class ProductCertificateForm {
  private readonly api = inject(ProductCertificatesApi);
  private readonly groups = inject(ProductGroupsApi);
  private readonly permissions = inject(PERMISSION_CHECKER);
  protected readonly context = injectRecordModal<ProductCertificate, ProductCertificate>();
  private readonly record = this.context.record;

  protected readonly canEdit = computed(() => this.permissions.can(PROCUREMENT_PERMISSIONS.productCertificate.edit));
  protected readonly successMessage = this.context.mode === 'create' ? 'Product certificate added.' : 'Product certificate saved.';

  protected readonly form = new FormGroup({
    code: new FormControl('', { nonNullable: true, validators: [requiredText, Validators.maxLength(30), trimmed(Validators.pattern(CERTIFICATE_CODE))] }),
    name: new FormControl('', { nonNullable: true, validators: [requiredText, Validators.maxLength(150)] }),
    description: new FormControl('', { nonNullable: true, validators: [Validators.maxLength(1000)] }),
    mainGroupIds: new FormControl<readonly number[]>([], { nonNullable: true }),
    subGroupIds: new FormControl<readonly number[]>([], { nonNullable: true }),
    remarks: new FormControl('', { nonNullable: true, validators: [Validators.maxLength(1000)] }),
    isActive: new FormControl(true, { nonNullable: true }),
  });

  // Null until they have come. What the certificate already names is shown from its own record meanwhile, so a bare number is never shown.
  private readonly mainOptions = toSignal(this.groups.options('main').pipe(catchError(() => of<readonly ProductGroupOption[]>([]))), { initialValue: null });
  private readonly subOptions = toSignal(this.groups.options('sub').pipe(catchError(() => of<readonly ProductGroupOption[]>([]))), { initialValue: null });
  protected readonly mainLoading = computed(() => this.mainOptions() === null);
  protected readonly subLoading = computed(() => this.subOptions() === null);
  protected readonly mainGroupOptions = computed(() => offeredAndHeld(this.mainOptions() ?? [], this.record?.mainGroups ?? []));
  protected readonly subGroupOptions = computed(() => offeredAndHeld(this.subOptions() ?? [], this.record?.subGroups ?? []));

  constructor() {
    const record = this.record;
    if (record !== null) {
      this.form.patchValue({
        code: record.code,
        name: record.name,
        description: record.description ?? '',
        mainGroupIds: record.mainGroups.map((group) => group.id),
        subGroupIds: record.subGroups.map((group) => group.id),
        remarks: record.remarks ?? '',
        isActive: record.isActive,
      });
    }
  }

  protected readonly save = (value: ReturnType<typeof this.form.getRawValue>): Promise<FormSaveResult<ProductCertificate>> => {
    // Both lists of groups are always sent: left out, the server keeps the ones it has, and an empty one takes them all away.
    const input = {
      code: value.code.trim(),
      name: value.name.trim(),
      description: textOrNull(value.description),
      remarks: textOrNull(value.remarks),
      mainGroupIds: value.mainGroupIds,
      subGroupIds: value.subGroupIds,
      isActive: value.isActive,
    };

    const record = this.record;
    return saveRecord(record === null ? this.api.create(input) : this.api.update(record.id, { ...input, version: record.version }), {
      'product_certificate.code_taken': 'code',
      'product_certificate.name_taken': 'name',
    });
  };
}
