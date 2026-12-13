import { Component, computed, inject } from '@angular/core';
import { FormControl, FormGroup, ReactiveFormsModule, Validators } from '@angular/forms';
import { requiredText, saveRecord, trimmed } from '@erp/core/records';
import { FormModal, FormSection, FormSpan, PERMISSION_CHECKER, Switch, TextInput, Textarea, injectRecordModal, type FormSaveResult } from '@erp/ui';
import { PROCUREMENT_PERMISSIONS } from '../permissions';
import { OTHER_NAMES_MESSAGES, namesFromText, otherNames, textFromNames } from '../record-parts/other-names';
import type { UnitOfMeasure } from './unit-of-measure-models';
import { UnitsOfMeasureApi } from './units-of-measure-api';

/** Letters, digits, hyphens and underscores: what the code of a unit may be, as the server judges it. */
const UNIT_CODE = /^[A-Za-z0-9_-]+$/;

/** A unit of measure: its code, its name, the other names it goes by (one to a line) and whether it is in use. */
@Component({
  selector: 'erp-unit-of-measure-form',
  imports: [ReactiveFormsModule, FormModal, FormSection, FormSpan, Switch, TextInput, Textarea],
  providers: [OTHER_NAMES_MESSAGES],
  templateUrl: './unit-of-measure-form.html',
})
export class UnitOfMeasureForm {
  private readonly api = inject(UnitsOfMeasureApi);
  private readonly permissions = inject(PERMISSION_CHECKER);
  protected readonly context = injectRecordModal<UnitOfMeasure, UnitOfMeasure>();

  protected readonly canEdit = computed(() => this.permissions.can(PROCUREMENT_PERMISSIONS.unitOfMeasure.edit));
  protected readonly successMessage = this.context.mode === 'create' ? 'Unit of measure added.' : 'Unit of measure saved.';

  protected readonly form = new FormGroup({
    code: new FormControl('', { nonNullable: true, validators: [requiredText, Validators.maxLength(10), trimmed(Validators.pattern(UNIT_CODE))] }),
    name: new FormControl('', { nonNullable: true, validators: [requiredText, Validators.maxLength(100)] }),
    aliases: new FormControl('', { nonNullable: true, validators: [otherNames] }),
    isActive: new FormControl(true, { nonNullable: true }),
  });

  constructor() {
    const record = this.context.record;
    if (record !== null) {
      this.form.patchValue({ code: record.code, name: record.name, aliases: textFromNames(record.aliases), isActive: record.isActive });
    }
  }

  protected readonly save = (value: ReturnType<typeof this.form.getRawValue>): Promise<FormSaveResult<UnitOfMeasure>> => {
    // The list of other names is always sent: left out, the server keeps the ones it has, and an empty one takes them all away.
    const input = { code: value.code.trim(), name: value.name.trim(), aliases: namesFromText(value.aliases), isActive: value.isActive };

    const record = this.context.record;
    return saveRecord(record === null ? this.api.create(input) : this.api.update(record.id, { ...input, version: record.version }), {
      'unit_of_measure.code_taken': 'code',
      'unit_of_measure.name_taken': 'name',
      'unit_of_measure.alias_taken': 'aliases',
    });
  };
}
