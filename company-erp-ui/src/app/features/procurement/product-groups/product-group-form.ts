import { Component, Signal, computed, effect, inject } from '@angular/core';
import { takeUntilDestroyed, toSignal } from '@angular/core/rxjs-interop';
import { FormControl, FormGroup, ReactiveFormsModule, Validators } from '@angular/forms';
import { requiredText, saveRecord } from '@erp/core/records';
import {
  FormModal,
  FormSection,
  FormSpan,
  PERMISSION_CHECKER,
  SegmentedControl,
  Select,
  Switch,
  TextInput,
  Textarea,
  injectRecordModal,
  type FormSaveResult,
  type SegmentedOption,
  type SelectOption,
} from '@erp/ui';
import { catchError, of, type Observable } from 'rxjs';
import { PROCUREMENT_PERMISSIONS } from '../permissions';
import { LEVEL_LABELS, groupLabel, type ProductGroup, type ProductGroupInput, type ProductGroupLevel, type ProductGroupOption } from './product-group-models';
import { ProductGroupsApi } from './product-groups-api';

/** The three types, in the order of the levels. */
const LEVEL_CHOICES: readonly SegmentedOption<ProductGroupLevel>[] = (Object.keys(LEVEL_LABELS) as ProductGroupLevel[]).map((level) => ({ value: level, label: LEVEL_LABELS[level] }));

/** What a dropdown offers, and the one the group already sits under even if it is no longer offered. */
function withHeld(offered: readonly SelectOption<number>[], id: number | null | undefined, label: string | null | undefined): readonly SelectOption<number>[] {
  return id && !offered.some((option) => option.value === id) ? [...offered, { value: id, label: label ?? String(id) }] : offered;
}

/** The names of the controls whose values stay when Save and New starts the form over: a run of groups is typed under the same one. */
const KEPT_ON_SAVE_AND_NEW = ['level', 'parentId'] as const;

/**
 * A item group: a main group, a sub group or a item group, with its number and description. A sub group is chosen a main group to sit under, and
 * a item group a sub group (and says which main group that is). The type is chosen when the group is added and cannot be changed afterwards, so a
 * saved group shows it and does not offer to change it. A new group starts as a sub group, and the third level is not offered when adding.
 */
@Component({
  selector: 'erp-product-group-form',
  imports: [ReactiveFormsModule, FormModal, FormSection, FormSpan, SegmentedControl, Select, Switch, TextInput, Textarea],
  templateUrl: './product-group-form.html',
})
export class ProductGroupForm {
  private readonly api = inject(ProductGroupsApi);
  private readonly permissions = inject(PERMISSION_CHECKER);
  protected readonly context = injectRecordModal<ProductGroup, ProductGroup>();

  protected readonly record = this.context.record;
  protected readonly viewing = this.context.mode === 'view';
  protected readonly creating = this.context.mode === 'create';
  protected readonly canEdit = computed(() => this.permissions.can(PROCUREMENT_PERMISSIONS.productGroup.edit));
  protected readonly successMessage = this.creating ? 'Item group added.' : 'Item group saved.';

  /** A new group is a main group or a sub group; the third level is shown only on a group that already has it. */
  protected readonly levelChoices = this.creating ? LEVEL_CHOICES.filter((choice) => choice.value !== 'product') : LEVEL_CHOICES;
  protected readonly kept = KEPT_ON_SAVE_AND_NEW;

  protected readonly form = new FormGroup({
    level: new FormControl<ProductGroupLevel>('sub', { nonNullable: true }),
    number: new FormControl('', { nonNullable: true, validators: [requiredText, Validators.maxLength(20)] }),
    description: new FormControl('', { nonNullable: true, validators: [requiredText, Validators.maxLength(500)] }),
    parentId: new FormControl<number | null>(null),
    isActive: new FormControl(true, { nonNullable: true }),
  });

  private readonly levelChanged = toSignal(this.form.controls.level.valueChanges);
  private readonly parentChanged = toSignal(this.form.controls.parentId.valueChanges);

  protected readonly level = computed(() => this.levelChanged() ?? this.form.controls.level.value);
  /** A main group sits under nothing; the other two sit under the group the person chooses. */
  protected readonly needsParent = computed(() => this.level() !== 'main');
  protected readonly parentLabel = computed(() => (this.level() === 'sub' ? LEVEL_LABELS.main : LEVEL_LABELS.sub));
  protected readonly parentPlaceholder = computed(() => `Choose a ${this.parentLabel().toLowerCase()}`);
  private readonly parentId = computed(() => (this.parentChanged() === undefined ? this.form.controls.parentId.value : this.parentChanged()));

  // A window that only looks asks for nothing; one that changes a group asks for what that group can sit under; one that adds a group, for both.
  private readonly mains = this.offered('sub', () => this.api.options('main'));
  private readonly subs = this.offered('product', () => this.api.options('sub'));

  /** The groups the one in the window can sit under, by number, and the one it sits under even if that is no longer offered. */
  protected readonly parentOptions = computed<readonly SelectOption<number>[]>(() => {
    const level = this.level();
    if (level === 'main') {
      return [];
    }

    const options = (level === 'sub' ? this.mains() : this.subs()).map((group) => this.optionOf(group));
    const held = this.record;
    if (held === null || held.level !== level) {
      return options;
    }

    const reference = level === 'sub' ? held.mainGroup : held.subGroup;
    return withHeld(options, held.parentId, reference === null ? null : groupLabel(reference));
  });

  /** Shown, never saved: the main group of the sub group a item group sits under, which follows the sub group chosen. */
  protected readonly mainGroupShown = new FormControl('—', { nonNullable: true });
  private readonly mainGroupText = computed(() => {
    if (this.level() !== 'product') {
      return '—';
    }

    const id = this.parentId();
    const record = this.record;
    const reference = this.subs().find((group) => group.id === id)?.mainGroup ?? (record !== null && record.parentId === id ? record.mainGroup : null);
    return reference === null || reference === undefined ? '—' : groupLabel(reference);
  });

  constructor() {
    // A group is put under one only while it has to be: the choice is asked for and required for a sub group and a item group.
    effect(() => {
      const parent = this.form.controls.parentId;
      parent.setValidators(this.needsParent() ? [Validators.required] : []);
      parent.updateValueAndValidity();
    });
    effect(() => this.mainGroupShown.setValue(this.mainGroupText()));

    const record = this.record;
    if (record !== null) {
      this.form.patchValue({
        level: record.level,
        number: record.number,
        description: record.description,
        parentId: record.parentId,
        isActive: record.isActive,
      });
    } else {
      // A group of another type is put under another kind of group, so the one that was chosen is of no use. (After the form is filled in: filling it in is not a choice.)
      this.form.controls.level.valueChanges.pipe(takeUntilDestroyed()).subscribe(() => this.form.controls.parentId.setValue(null));
    }
  }

  protected readonly save = (value: ReturnType<typeof this.form.getRawValue>): Promise<FormSaveResult<ProductGroup>> => {
    const input: ProductGroupInput = {
      level: value.level,
      number: value.number.trim(),
      description: value.description.trim(),
      parentId: value.level === 'main' ? null : value.parentId,
      isActive: value.isActive,
    };

    const record = this.record;
    return saveRecord(record === null ? this.api.create(input) : this.api.update(record.id, { ...input, version: record.version }), {
      'product_group.number_taken': 'number',
      'product_group.parent_unavailable': 'parentId',
      'product_group.level_fixed': 'level',
    });
  };

  /** A group in a dropdown: its number and what it is called, and for a sub group the main group it belongs to under them. */
  private optionOf(group: ProductGroupOption): SelectOption<number> {
    return group.mainGroup === null
      ? { value: group.id, label: groupLabel(group) }
      : { value: group.id, label: groupLabel(group), description: `${LEVEL_LABELS.main} ${groupLabel(group.mainGroup)}` };
  }

  /** The groups of a level that can be chosen, unless this window has no use for them; one that cannot be had offers nothing. */
  private offered(level: 'sub' | 'product', call: () => Observable<readonly ProductGroupOption[]>): Signal<readonly ProductGroupOption[]> {
    const wanted = !this.viewing && (this.record === null || this.record.level === level);
    return toSignal(wanted ? call().pipe(catchError(() => of<readonly ProductGroupOption[]>([]))) : of<readonly ProductGroupOption[]>([]), { initialValue: [] });
  }
}
