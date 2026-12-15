import { Component, computed, inject } from '@angular/core';
import { toSignal } from '@angular/core/rxjs-interop';
import { FormControl, FormGroup, ReactiveFormsModule, Validators } from '@angular/forms';
import { CountryDirectory, EmirateDirectory } from '@erp/core';
import { requiredText, saveRecord, trimmed } from '@erp/core/records';
import { FormModal, FormSection, FormSpan, PERMISSION_CHECKER, Select, Switch, TextInput, Textarea, injectRecordModal, type FormSaveResult } from '@erp/ui';
import { PROCUREMENT_PERMISSIONS } from '../permissions';
import { OTHER_NAMES_MESSAGES, namesFromText, otherNames, textFromNames } from '../record-parts/other-names';
import type { Manufacturer } from './manufacturer-models';
import { ManufacturersApi } from './manufacturers-api';

/** The one country whose records name an emirate. */
const EMIRATES = 'AE';

/** Letters, digits, hyphens and underscores: what a manufacturer ID may be, as the server judges it. */
const MANUFACTURER_ID = /^[A-Za-z0-9_-]+$/;

/**
 * A manufacturer: its ID (which it need not have), its name, the country it is in (and the emirate, in the United Arab Emirates), the other names it goes by (one to a line) and
 * whether it is in use. Two manufacturers may go by one name when both have an ID, which is what the ID is for.
 */
@Component({
  selector: 'erp-manufacturer-form',
  imports: [ReactiveFormsModule, FormModal, FormSection, FormSpan, Select, Switch, TextInput, Textarea],
  providers: [OTHER_NAMES_MESSAGES],
  templateUrl: './manufacturer-form.html',
})
export class ManufacturerForm {
  private readonly api = inject(ManufacturersApi);
  private readonly permissions = inject(PERMISSION_CHECKER);
  private readonly countries = inject(CountryDirectory);
  protected readonly emirates = inject(EmirateDirectory);
  protected readonly context = injectRecordModal<Manufacturer, Manufacturer>();

  protected readonly viewing = this.context.mode === 'view';
  protected readonly canEdit = computed(() => this.permissions.can(PROCUREMENT_PERMISSIONS.manufacturer.edit));
  protected readonly successMessage = this.context.mode === 'create' ? 'Manufacturer added.' : 'Manufacturer saved.';

  /** The active countries, and the one the manufacturer already has even if it is no longer active. */
  protected readonly countryOptions = computed(() => this.countries.options(this.context.record?.countryCode ?? null));

  protected readonly form = new FormGroup({
    code: new FormControl('', { nonNullable: true, validators: [Validators.maxLength(30), trimmed(Validators.pattern(MANUFACTURER_ID))] }),
    name: new FormControl('', { nonNullable: true, validators: [requiredText, Validators.maxLength(200)] }),
    countryCode: new FormControl<string | null>(null),
    emirateCode: new FormControl<string | null>(null),
    aliases: new FormControl('', { nonNullable: true, validators: [otherNames] }),
    isActive: new FormControl(true, { nonNullable: true }),
  });

  private readonly countryChanged = toSignal(this.form.controls.countryCode.valueChanges);

  /** Whether the country is the United Arab Emirates, which is when an emirate is asked for. */
  protected readonly inEmirates = computed(() => (this.countryChanged() === undefined ? this.form.controls.countryCode.value : this.countryChanged()) === EMIRATES);

  constructor() {
    this.countries.reload();

    const record = this.context.record;
    if (record !== null) {
      this.form.patchValue({
        code: record.code ?? '',
        name: record.name,
        countryCode: record.countryCode,
        emirateCode: record.emirateCode,
        aliases: textFromNames(record.aliases),
        isActive: record.isActive,
      });
    }
  }

  protected readonly save = (value: ReturnType<typeof this.form.getRawValue>): Promise<FormSaveResult<Manufacturer>> => {
    // The list of other names is always sent: left out, the server keeps the ones it has, and an empty one takes them all away.
    // An emirate goes with the United Arab Emirates only: for any other country none is sent.
    // The ID is always sent, as the text: an empty one takes the ID away, and one that is not sent would leave it.
    const input = {
      code: value.code.trim(),
      name: value.name.trim(),
      countryCode: value.countryCode,
      emirateCode: value.countryCode === EMIRATES ? value.emirateCode : null,
      aliases: namesFromText(value.aliases),
      isActive: value.isActive,
    };

    const record = this.context.record;
    return saveRecord(record === null ? this.api.create(input) : this.api.update(record.id, { ...input, version: record.version }), {
      'manufacturer.code_taken': 'code',
      'manufacturer.name_taken': 'name',
      'manufacturer.alias_taken': 'aliases',
    });
  };
}
