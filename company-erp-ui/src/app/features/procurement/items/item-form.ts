import { Component, DestroyRef, Signal, computed, inject, signal } from '@angular/core';
import { takeUntilDestroyed, toSignal } from '@angular/core/rxjs-interop';
import { FormControl, FormGroup, ReactiveFormsModule, Validators } from '@angular/forms';
import type { NewItemRequest } from '@erp/core';
import { requiredText, saveRecord, textOrNull, trimmed } from '@erp/core/records';
import {
  Alert,
  FormGrid,
  FormModal,
  FormSpan,
  MultiSelect,
  PERMISSION_CHECKER,
  Select,
  Switch,
  Tab,
  TabContent,
  Tabs,
  TextInput,
  Textarea,
  injectRecordModal,
  type FormSaveResult,
  type SelectOption,
} from '@erp/ui';
import { catchError, of, type Observable } from 'rxjs';
import { PROCUREMENT_PERMISSIONS } from '../permissions';
import { groupLabel } from '../product-groups/product-group-models';
import { sayAboveTheForm } from '../record-parts/above-the-form';
import { CustomerNumbers } from './customer-numbers';
import type { CustomerPartNumber, ItemDetail, ItemInput } from './item-models';
import { ITEM_START } from './item-start';
import { ItemSuppliers } from './item-suppliers';
import { ItemsApi } from './items-api';

/** Letters, digits, hyphens and underscores: what an item ID may be, as the server judges it. */
const ITEM_ID = /^[A-Za-z0-9_-]+$/;

/** The fields of the first tab, which is nearly all of them, for marking it when one of them is wrong. */
const DETAIL_FIELDS = [
  'code',
  'name',
  'specification',
  'mainGroupId',
  'subGroupId',
  'unitId',
  'manufacturerId',
  'manufacturerPartNumber',
] as const;
const SUPPLIER_FIELDS = ['supplierIds'] as const;

/** The parts of the form that are tables: what the server says about one of them is said above the form. */
const TABLES = ['customerCodes'] as const;

/** What a dropdown offers, and the one the item already has even if it is no longer offered. */
function withHeld(offered: readonly SelectOption<number>[], id: number | null | undefined, label: string | null | undefined): readonly SelectOption<number>[] {
  return id && !offered.some((option) => option.value === id) ? [...offered, { value: id, label: label ?? String(id) }] : offered;
}

/**
 * The server names one field for the group (`productGroupId`), and the form has two dropdowns for it: what the server says about the group goes beside the one the person
 * chose last, so that it is not left without a place.
 */
function besideTheGroup<T>(
  result: FormSaveResult<T>,
  field: 'mainGroupId' | 'subGroupId',
): FormSaveResult<T> {
  if (result.ok || result.fieldErrors?.['productGroupId'] === undefined) {
    return result;
  }

  const said = result.fieldErrors['productGroupId'];
  const others = Object.entries(result.fieldErrors).filter(([name]) => name !== 'productGroupId');
  return { ...result, fieldErrors: { ...Object.fromEntries(others), [field]: said } };
}

/** Whether two lists name the same ids, whatever their order. */
const sameIds = (a: readonly number[], b: readonly number[]): boolean => a.length === b.length && [...a].sort().join() === [...b].sort().join();

/**
 * An item: its ID, name, specification, main group and sub group, unit of measure, manufacturer and part number on the first of three tabs, then the numbers
 * its customers call it by, then the suppliers named for it. A supplier is shown by its ID and never by its name.
 *
 * The groups are two dropdowns, as the product groups are listed: the main group, then the sub groups of that main group. What is saved is the one group the item is listed under,
 * the sub group, or the main group when the person chose no sub group (the third level of the product groups is the list of the items, so it is never offered).
 *
 * Another screen can open it for an item a customer's file named (`createItem`, docs/adr/0053): it then starts with what the file said (the name, the
 * specification, the unit, the manufacturer and its part number, the customer's number for it), and the rest is for the person to fill in.
 */
@Component({
  selector: 'erp-item-form',
  imports: [ReactiveFormsModule, Alert, CustomerNumbers, FormGrid, FormModal, FormSpan, ItemSuppliers, MultiSelect, Select, Switch, Tab, TabContent, Tabs, TextInput, Textarea],
  templateUrl: './item-form.html',
  styleUrl: './item-form.scss',
})
export class ItemForm {
  private readonly api = inject(ItemsApi);
  private readonly permissions = inject(PERMISSION_CHECKER);
  private readonly destroyRef = inject(DestroyRef);
  /** What a customer's file said of the item, when another screen opened this window for one; otherwise null. */
  private readonly start = inject(ITEM_START, { optional: true });
  protected readonly context = injectRecordModal<ItemDetail, ItemDetail>();

  protected readonly record = this.context.record;
  protected readonly viewing = this.context.mode === 'view';
  protected readonly canEdit = computed(() => this.permissions.can(PROCUREMENT_PERMISSIONS.item.edit));
  protected readonly successMessage = this.context.mode === 'create' ? 'Item added.' : 'Item saved.';
  protected readonly tab = signal<string | null>('details');
  /** The Suppliers tab has been shown: who is asked about the item is worked out by the server only for a person who looks. */
  protected readonly suppliersShown = signal(false);
  /** Counts up when the item has been saved, so that who is asked about it is read again. */
  protected readonly reloads = signal(0);

  protected readonly form = new FormGroup({
    code: new FormControl('', {
      nonNullable: true,
      validators: [requiredText, Validators.maxLength(30), trimmed(Validators.pattern(ITEM_ID))],
    }),
    name: new FormControl('', {
      nonNullable: true,
      validators: [requiredText, Validators.maxLength(200)],
    }),
    specification: new FormControl('', {
      nonNullable: true,
      validators: [Validators.maxLength(4000)],
    }),
    mainGroupId: new FormControl<number | null>(null),
    subGroupId: new FormControl<number | null>(null),
    unitId: new FormControl<number | null>(null),
    manufacturerId: new FormControl<number | null>(null),
    manufacturerPartNumber: new FormControl('', { nonNullable: true, validators: [Validators.maxLength(100)] }),
    isActive: new FormControl(true, { nonNullable: true }),
    customerCodes: new FormControl<readonly CustomerPartNumber[]>([], { nonNullable: true }),
    supplierIds: new FormControl<readonly number[]>([], { nonNullable: true }),
  });

  private readonly mainGroupChanged = toSignal(this.form.controls.mainGroupId.valueChanges);
  private readonly codesChanged = toSignal(this.form.controls.customerCodes.valueChanges);
  private readonly suppliersChanged = toSignal(this.form.controls.supplierIds.valueChanges);
  private readonly formEvents = toSignal(this.form.events);

  /** The main group chosen, which decides what the sub group offers. */
  protected readonly mainGroupId = computed(
    () => this.mainGroupChanged() ?? this.form.controls.mainGroupId.value,
  );
  protected readonly customerCodes = computed(
    () => this.codesChanged() ?? this.form.controls.customerCodes.value,
  );
  protected readonly supplierIds = computed(
    () => this.suppliersChanged() ?? this.form.controls.supplierIds.value,
  );
  /** The suppliers named above are not the ones the item has saved, so who is asked below is as it was before. */
  protected readonly suppliersUnsaved = computed(() => !sameIds(this.supplierIds(), this.record?.suppliers.map((supplier) => supplier.id) ?? []));

  protected readonly detailsInvalid = computed(() => this.anyWrong(DETAIL_FIELDS));
  protected readonly suppliersInvalid = computed(() => this.anyWrong(SUPPLIER_FIELDS));

  private readonly groups = this.offered(() => this.api.productGroups());
  private readonly units = this.offered(() => this.api.units());
  private readonly manufacturers = this.offered(() => this.api.manufacturers());
  private readonly offeredSuppliers = this.offered(() => this.api.supplierIds());
  /** The customers a number can be given for. */
  protected readonly customers = this.offered(() => this.api.customers());

  /** The main groups, by number, and the one the item already has even if it is no longer offered. */
  protected readonly mainGroupOptions = computed(() =>
    withHeld(
      this.groups()
        .filter((group) => group.level === 'main')
        .map((group) => ({ value: group.id, label: groupLabel(group) })),
      this.record?.mainGroup?.id,
      this.record?.mainGroup ? groupLabel(this.record.mainGroup) : null,
    ),
  );
  /** The sub groups of the main group chosen, by number, and the one the item already has when its main group is the one chosen, even if it is no longer offered. */
  protected readonly subGroupOptions = computed(() => {
    const main = this.mainGroupId();
    const held = this.record?.subGroup ?? null;
    return withHeld(
      this.groups()
        .filter((group) => group.level === 'sub' && main !== null && group.mainGroup?.id === main)
        .map((group) => ({ value: group.id, label: groupLabel(group) })),
      held !== null && this.record?.mainGroup?.id === main ? held.id : null,
      held === null ? null : groupLabel(held),
    );
  });
  /** What the sub group says while it has nothing to offer. */
  protected readonly subGroupEmpty = computed(() =>
    this.mainGroupId() === null
      ? 'Choose a main group first.'
      : 'This main group has no sub groups.',
  );
  /** A unit is chosen by its code, with its name beside it in the list. */
  protected readonly unitOptions = computed(() =>
    withHeld(
      this.units().map((unit) => ({ value: unit.id, label: unit.code, description: unit.name })),
      this.record?.unitId,
      this.record?.unit,
    ),
  );
  protected readonly manufacturerOptions = computed(() =>
    withHeld(
      this.manufacturers().map((manufacturer) => ({ value: manufacturer.id, label: manufacturer.name })),
      this.record?.manufacturerId,
      this.record?.manufacturer,
    ),
  );
  /** The suppliers on offer, by ID only, and the ones the item already names even if they are no longer offered. */
  protected readonly supplierOptions = computed<readonly SelectOption<number>[]>(() => {
    const options = this.offeredSuppliers().map((supplier) => ({ value: supplier.id, label: supplier.code }));
    const kept = (this.record?.suppliers ?? []).filter((held) => !options.some((option) => option.value === held.id)).map((held) => ({ value: held.id, label: held.code }));
    return [...options, ...kept];
  });

  /** Said above the form when the file names a manufacturer that none of the company's goes by, so that the empty box is no surprise. */
  protected readonly manufacturerNote =
    this.start !== null && this.start.manufacturerId === null && this.start.manufacturerName !== null
      ? `The file names the manufacturer "${this.start.manufacturerName}", which none of your manufacturers goes by, so none is chosen. Choose one, or leave it empty.`
      : null;

  /** Whether the ID in the box is the one the application proposed. */
  private readonly proposed = signal<string | null>(null);
  protected readonly codeHint = computed(() => (this.proposed() ? 'The next free number. You can change it.' : 'Up to 30 letters, digits, hyphens or underscores.'));

  constructor() {
    if (this.record !== null) {
      const record = this.record;
      this.form.patchValue({
        code: record.code,
        name: record.name,
        specification: record.specification ?? '',
        mainGroupId: record.mainGroup?.id ?? null,
        subGroupId: record.subGroup?.id ?? null,
        unitId: record.unitId,
        manufacturerId: record.manufacturerId,
        manufacturerPartNumber: record.manufacturerPartNumber ?? '',
        isActive: record.isActive,
        customerCodes: record.customerCodes,
        supplierIds: record.suppliers.map((supplier) => supplier.id),
      });
    } else {
      this.proposeCode();
      if (this.start !== null) {
        this.startWith(this.start);
      }
    }

    // A sub group belongs to one main group, so choosing another main group leaves the sub group empty. (After the form is filled in: filling it in is not a choice.)
    this.form.controls.mainGroupId.valueChanges
      .pipe(takeUntilDestroyed())
      .subscribe(() => this.form.controls.subGroupId.setValue(null));
  }

  /** Starts the form with what the customer's file said of the item. It is the person's to complete, so nothing in it counts as typed yet. */
  private startWith(start: NewItemRequest): void {
    this.form.patchValue({
      name: start.name,
      specification: start.specification ?? '',
      unitId: start.unitId,
      manufacturerId: start.manufacturerId,
      manufacturerPartNumber: start.manufacturerPartNumber ?? '',
      customerCodes: start.customerNumber === null ? [] : [{ id: null, ...start.customerNumber }],
    });
  }

  protected setCustomerCodes(codes: readonly CustomerPartNumber[]): void {
    this.form.controls.customerCodes.setValue(codes);
    this.form.controls.customerCodes.markAsDirty();
  }

  /** The item is saved: who is asked about it is read again, and after Save and New the form starts over on its first tab with the next ID. */
  protected onSaved(): void {
    this.reloads.update((count) => count + 1);
    if (this.context.mode === 'create') {
      this.tab.set('details');
      // The form is reset just after this: the number goes in once it has been.
      queueMicrotask(() => this.proposeCode());
    }
  }

  /** What a dropdown can choose from. A view shows what the item holds and nothing else, so it asks for nothing; one that cannot be had offers nothing. */
  private offered<T>(call: () => Observable<readonly T[]>): Signal<readonly T[]> {
    return toSignal(this.viewing ? of<readonly T[]>([]) : call().pipe(catchError(() => of<readonly T[]>([]))), { initialValue: [] });
  }

  /** Fills in the next free ID, unless the person has typed one meanwhile. */
  private proposeCode(): void {
    this.api
      .nextCode()
      .pipe(
        catchError(() => of(null)),
        takeUntilDestroyed(this.destroyRef),
      )
      .subscribe((code) => {
        const control = this.form.controls.code;
        if (code !== null && control.pristine && control.value === '') {
          control.setValue(code);
          this.proposed.set(code);
        }
      });
  }

  private anyWrong(fields: readonly (keyof typeof this.form.controls)[]): boolean {
    this.formEvents();
    return fields.some((name) => this.form.controls[name].touched && this.form.controls[name].invalid);
  }

  protected readonly save = async (value: ReturnType<typeof this.form.getRawValue>): Promise<FormSaveResult<ItemDetail>> => {
    // Both lists are always sent: left out, the server keeps the ones it has, and an empty one takes them all away.
    const input: ItemInput = {
      code: value.code.trim(),
      name: value.name.trim(),
      specification: textOrNull(value.specification),
      productGroupId: value.subGroupId ?? value.mainGroupId,
      unitId: value.unitId,
      manufacturerId: value.manufacturerId,
      manufacturerPartNumber: textOrNull(value.manufacturerPartNumber),
      isActive: value.isActive,
      customerCodes: value.customerCodes.map(({ customerId, materialNumber }) => ({ customerId, materialNumber })),
      supplierIds: value.supplierIds,
    };

    const record = this.record;
    const result = await saveRecord(
      record === null
        ? this.api.create(input)
        : this.api.update(record.id, { ...input, version: record.version }),
      {
        'item.code_taken': 'code',
      },
    );
    return sayAboveTheForm(
      besideTheGroup(result, value.subGroupId === null ? 'mainGroupId' : 'subGroupId'),
      TABLES,
    );
  };
}
