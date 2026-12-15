import { Component, DestroyRef, Signal, computed, inject, signal } from '@angular/core';
import { takeUntilDestroyed, toSignal } from '@angular/core/rxjs-interop';
import { FormControl, FormGroup, ReactiveFormsModule, Validators } from '@angular/forms';
import { ManufacturerSearch, manufacturerSelectOption, type NewItemRequest } from '@erp/core';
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
import type { CustomerPartNumber, ItemDetail, ItemInput, ItemSupplierDetail } from './item-models';
import { ITEM_START } from './item-start';
import { ItemSupplierRows } from './item-supplier-rows';
import { ItemSuppliers } from './item-suppliers';
import { ItemsApi } from './items-api';

/** Letters, digits, hyphens and underscores: what an item ID may be, as the server judges it. */
const ITEM_ID = /^[A-Za-z0-9_-]+$/;

/** The fields of the first tab, which is nearly all of them, for marking it when one of them is wrong. */
const DETAIL_FIELDS = [
  'code',
  'productGroupCode',
  'adnocMaterialNumber',
  'name',
  'specification',
  'mainGroupId',
  'subGroupId',
  'unitId',
  'manufacturerIds',
  'manufacturerPartNumber',
] as const;
const SUPPLIER_FIELDS = ['suppliers'] as const;

/** The parts of the form that are tables: what the server says about one of them is said above the form. (The suppliers' table says it itself, above the table.) */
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

/** Whether two names are the same name: as the server compares them, without the spaces round them and between words more than one, whatever their case. */
const sameName = (a: string, b: string): boolean => a.trim().replace(/\s+/g, ' ').toLowerCase() === b.trim().replace(/\s+/g, ' ').toLowerCase();

/**
 * The server may name what is wrong with the suppliers as the suppliers (`suppliers`, or a path in them such as `suppliers[0].approvals`) or, as it always has, as the list of ids
 * (`supplierIds`): the form has one table for all of it, so what it says is put beside the table, which says it above itself.
 */
function besideTheSuppliers<T>(result: FormSaveResult<T>): FormSaveResult<T> {
  if (result.ok || result.fieldErrors === undefined) {
    return result;
  }

  const about = /^(suppliers|supplierIds)(\[|\.|$)/i;
  const said = Object.entries(result.fieldErrors).flatMap(([name, messages]) => (about.test(name) ? messages : []));
  if (said.length === 0) {
    return result;
  }

  const others = Object.entries(result.fieldErrors).filter(([name]) => !about.test(name));
  return { ...result, fieldErrors: { ...Object.fromEntries(others), suppliers: said } };
}

/** Whether two lists name the same ids, whatever their order. */
const sameIds = (a: readonly number[], b: readonly number[]): boolean => a.length === b.length && [...a].sort().join() === [...b].sort().join();

/**
 * An item: its ID, name, specification, main group and sub group, unit of measure, manufacturers (any number of them) and part number on the first of three tabs, then the numbers
 * its customers call it by, then the suppliers named for it. A supplier is shown by its ID and never by its name.
 *
 * The manufacturers are one box that asks the server as the person types, as the Supplier window's "Manufacturers it deals in" does. An item may have a hundred and more (an approved vendor
 * list names many), and what is sent is the whole list: as it was loaded when the person changed nothing there.
 *
 * The groups are two dropdowns, as the product groups are listed: the main group, then the sub groups of that main group. What is saved is the one group the item is listed under,
 * the sub group, or the main group when the person chose no sub group (the third level of the product groups is the list of the items, so it is never offered).
 *
 * Another screen can open it for an item a customer's file named (`createItem`, docs/adr/0053): it then starts with what the file said (the name, the
 * specification, the unit, the manufacturer, which is the one the file names, and its part number, the customer's number for it), and the rest is for the person to fill in.
 */
@Component({
  selector: 'erp-item-form',
  imports: [ReactiveFormsModule, Alert, CustomerNumbers, FormGrid, FormModal, FormSpan, ItemSupplierRows, ItemSuppliers, MultiSelect, Select, Switch, Tab, TabContent, Tabs, TextInput, Textarea],
  templateUrl: './item-form.html',
  styleUrl: './item-form.scss',
})
export class ItemForm {
  private readonly api = inject(ItemsApi);
  private readonly permissions = inject(PERMISSION_CHECKER);
  private readonly destroyRef = inject(DestroyRef);
  private readonly manufacturers = inject(ManufacturerSearch);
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
    productGroupCode: new FormControl('', {
      nonNullable: true,
      validators: [Validators.maxLength(30)],
    }),
    adnocMaterialNumber: new FormControl('', {
      nonNullable: true,
      validators: [Validators.maxLength(100)],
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
    /** The manufacturers the item may come from, by id, in the order they were loaded or chosen in. */
    manufacturerIds: new FormControl<readonly number[]>([], { nonNullable: true }),
    manufacturerPartNumber: new FormControl('', { nonNullable: true, validators: [Validators.maxLength(100)] }),
    isActive: new FormControl(true, { nonNullable: true }),
    customerCodes: new FormControl<readonly CustomerPartNumber[]>([], { nonNullable: true }),
    /** The suppliers named for the item, by ID, each with what it is approved for there. */
    suppliers: new FormControl<readonly ItemSupplierDetail[]>([], { nonNullable: true }),
  });

  private readonly mainGroupChanged = toSignal(this.form.controls.mainGroupId.valueChanges);
  private readonly codesChanged = toSignal(this.form.controls.customerCodes.valueChanges);
  private readonly suppliersChanged = toSignal(this.form.controls.suppliers.valueChanges);
  private readonly formEvents = toSignal(this.form.events);

  /** The main group chosen, which decides what the sub group offers. */
  protected readonly mainGroupId = computed(
    () => this.mainGroupChanged() ?? this.form.controls.mainGroupId.value,
  );
  protected readonly customerCodes = computed(
    () => this.codesChanged() ?? this.form.controls.customerCodes.value,
  );
  protected readonly suppliers = computed(() => this.suppliersChanged() ?? this.form.controls.suppliers.value);
  protected readonly supplierIds = computed(() => this.suppliers().map((supplier) => supplier.id));
  /** The suppliers named above are not the ones the item has saved, so who is asked below is as it was before. (What a supplier is approved for changes nobody's being asked.) */
  protected readonly suppliersUnsaved = computed(() => !sameIds(this.supplierIds(), this.record?.suppliers.map((supplier) => supplier.id) ?? []));
  /** What the server said about the suppliers, which has no box to stand beside: it is said above their table. */
  protected readonly suppliersProblem = computed(() => {
    this.formEvents();
    const control = this.form.controls.suppliers;
    const said: unknown = control.errors?.['server'];
    return control.touched && typeof said === 'string' ? said : null;
  });

  protected readonly detailsInvalid = computed(() => this.anyWrong(DETAIL_FIELDS));
  protected readonly suppliersInvalid = computed(() => this.anyWrong(SUPPLIER_FIELDS));

  private readonly groups = this.offered(() => this.api.productGroups());
  private readonly units = this.offered(() => this.api.units());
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
  /** A company has thousands of manufacturers, so the Manufacturers box asks the server as the person types (by ID, name or other name): the options of its list are whatever the server answers. */
  protected readonly findManufacturers = this.manufacturers.selectSearch;
  /** The manufacturer a customer's file started the window with, named as the server calls it once the server has been asked for its id. */
  private readonly startedWith = signal<readonly SelectOption<number>[]>([]);
  /** The server has been asked what the manufacturer the window started with is called, and has not answered: the box says it is loading rather than show a bare number. */
  protected readonly namingStart = signal(false);
  /**
   * What the manufacturers the form holds are called: the item's own are named by the labels the server wrote with it ("ID · name"), with nothing asked (a view asks for nothing); the
   * one a customer's file started the window with is asked of the server by its id.
   */
  protected readonly heldManufacturers = computed<readonly SelectOption<number>[]>(() => [
    ...(this.record?.manufacturers ?? []).map((manufacturer) => ({ value: manufacturer.id, label: manufacturer.name })),
    ...this.startedWith(),
  ]);
  /**
   * Said above the form when the file names a manufacturer that the server could not match to one of the company's, so that the empty box is no surprise. It is either that none
   * goes by the name, or that more than one does (two manufacturers that have an ID may share a name), which the server never guesses at: the server is asked for the name to tell which.
   */
  protected readonly manufacturerNote = signal<string | null>(
    this.start !== null && this.start.manufacturerId === null && this.start.manufacturerName !== null
      ? `The file names the manufacturer "${this.start.manufacturerName}", which none of your manufacturers goes by, so none is chosen. Choose one, or leave it empty.`
      : null,
  );

  /** Whether the ID in the box is the one the application proposed. */
  private readonly proposed = signal<string | null>(null);
  protected readonly codeHint = computed(() => (this.proposed() ? 'The next free number. You can change it.' : 'Up to 30 letters, digits, hyphens or underscores.'));

  constructor() {
    if (this.record !== null) {
      const record = this.record;
      this.form.patchValue({
        code: record.code,
        productGroupCode: record.productGroupCode ?? '',
        adnocMaterialNumber: record.adnocMaterialNumber ?? '',
        name: record.name,
        specification: record.specification ?? '',
        mainGroupId: record.mainGroup?.id ?? null,
        subGroupId: record.subGroup?.id ?? null,
        unitId: record.unitId,
        manufacturerIds: record.manufacturerIds,
        manufacturerPartNumber: record.manufacturerPartNumber ?? '',
        isActive: record.isActive,
        customerCodes: record.customerCodes,
        suppliers: record.suppliers,
      });
    } else {
      this.proposeCode();
      if (this.start !== null) {
        this.startWith(this.start);
      }
    }

    this.tellWhetherSeveralGoByTheName();

    // A sub group belongs to one main group, so choosing another main group leaves the sub group empty. (After the form is filled in: filling it in is not a choice.)
    this.form.controls.mainGroupId.valueChanges
      .pipe(takeUntilDestroyed())
      .subscribe(() => this.form.controls.subGroupId.setValue(null));
  }

  /** The file names a manufacturer that was not matched: if two or more of the company's have exactly that name, say that, which is not the same as there being none. */
  private tellWhetherSeveralGoByTheName(): void {
    const named = this.start?.manufacturerId === null ? this.start.manufacturerName : null;
    if (named === null || named === undefined) {
      return;
    }

    this.manufacturers
      .search(named)
      .pipe(
        // The server cannot be asked: what is said stays what it was.
        catchError(() => of([])),
        takeUntilDestroyed(this.destroyRef),
      )
      .subscribe((found) => {
        if (found.filter((manufacturer) => sameName(manufacturer.name, named)).length >= 2) {
          this.manufacturerNote.set(
            `The file names the manufacturer "${named}", and more than one of your manufacturers goes by this name, so none is chosen. Choose one, or leave it empty.`,
          );
        }
      });
  }

  /**
   * Starts the form with what the customer's file said of the item. It is the person's to complete, so nothing in it counts as typed yet. A file names one manufacturer: the box starts
   * with it when one of the company's was found for it, and empty when none was (the note above the form says so).
   */
  private startWith(start: NewItemRequest): void {
    this.form.patchValue({
      name: start.name,
      specification: start.specification ?? '',
      unitId: start.unitId,
      manufacturerIds: start.manufacturerId === null ? [] : [start.manufacturerId],
      manufacturerPartNumber: start.manufacturerPartNumber ?? '',
      customerCodes: start.customerNumber === null ? [] : [{ id: null, ...start.customerNumber }],
    });

    if (start.manufacturerId !== null) {
      this.nameStartedManufacturer(start.manufacturerId);
    }
  }

  /** Asks the server what the manufacturer the file started the window with is called. Where it cannot say, the box shows its id, which can still be seen and taken away. */
  private nameStartedManufacturer(id: number): void {
    this.namingStart.set(true);
    this.manufacturers
      .byIds([id])
      .pipe(
        catchError(() => of([])),
        takeUntilDestroyed(this.destroyRef),
      )
      .subscribe((found) => {
        this.startedWith.set(found.map(manufacturerSelectOption));
        this.namingStart.set(false);
      });
  }

  protected setCustomerCodes(codes: readonly CustomerPartNumber[]): void {
    this.form.controls.customerCodes.setValue(codes);
    this.form.controls.customerCodes.markAsDirty();
  }

  protected setSuppliers(suppliers: readonly ItemSupplierDetail[]): void {
    this.form.controls.suppliers.setValue(suppliers);
    this.form.controls.suppliers.markAsDirty();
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
    // The lists are always sent whole (the customers' part numbers, the manufacturers, the suppliers and what each is approved for): left out, the server keeps the ones it has, and an empty one
    // takes them all away. The manufacturers go as they were loaded when the person changed nothing there.
    const input: ItemInput = {
      code: value.code.trim(),
      productGroupCode: textOrNull(value.productGroupCode),
      adnocMaterialNumber: textOrNull(value.adnocMaterialNumber),
      name: value.name.trim(),
      specification: textOrNull(value.specification),
      productGroupId: value.subGroupId ?? value.mainGroupId,
      unitId: value.unitId,
      manufacturerIds: value.manufacturerIds,
      manufacturerPartNumber: textOrNull(value.manufacturerPartNumber),
      isActive: value.isActive,
      customerCodes: value.customerCodes.map(({ customerId, materialNumber }) => ({ customerId, materialNumber })),
      suppliers: value.suppliers.map((supplier) => ({
        supplierId: supplier.id,
        approvals: supplier.approvals.map((approval) => ({ manufacturerId: approval.manufacturerId, remarks: textOrNull(approval.remarks) })),
      })),
    };

    const record = this.record;
    const result = await saveRecord(
      record === null
        ? this.api.create(input)
        : this.api.update(record.id, { ...input, version: record.version }),
      {
        'item.code_taken': 'code',
        'item.manufacturer_unavailable': 'manufacturerIds',
        'item.approval_manufacturer_not_dealt': 'suppliers',
      },
    );
    const said = sayAboveTheForm(besideTheGroup(besideTheSuppliers(result), value.subGroupId === null ? 'mainGroupId' : 'subGroupId'), TABLES);
    if (!said.ok && said.fieldErrors?.['suppliers'] !== undefined) {
      // Their table is on the tab that is not shown: the person is taken there.
      this.tab.set('suppliers');
    }
    return said;
  };
}
