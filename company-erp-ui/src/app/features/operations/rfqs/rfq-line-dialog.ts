import { Component, DestroyRef, computed, inject, signal } from '@angular/core';
import { takeUntilDestroyed, toSignal } from '@angular/core/rxjs-interop';
import { FormArray, FormControl, FormGroup, ReactiveFormsModule, Validators, type ValidationErrors, type ValidatorFn } from '@angular/forms';
import { ManufacturerSearch } from '@erp/core';
import { requiredText, textOrNull } from '@erp/core/records';
import {
  Alert,
  Button,
  Checkbox,
  DatePicker,
  FormGrid,
  FormModal,
  FormSection,
  FormSpan,
  IconButton,
  Lookup,
  MultiSelect,
  PERMISSION_CHECKER,
  Select,
  TextInput,
  Textarea,
  injectModal,
  provideValidationMessages,
  type FormSaveResult,
  type LookupOption,
  type LookupResolve,
  type LookupSearch,
  type SelectOption,
} from '@erp/ui';
import { catchError, debounceTime, filter, firstValueFrom, map, merge, of, tap } from 'rxjs';
import { supplierLabel } from '../record-parts/supplier-name';
import {
  BASIS_WORDS,
  MAX_DETAILS,
  namesOnly,
  type CertificateChoice,
  type CertificateScope,
  type ItemChoice,
  type LineCertificate,
  type ProductGroupChoice,
  type RfqLineRow,
  type SupplierResolution,
  type UnitChoice,
} from './rfq-models';
import { RfqsApi } from './rfqs-api';

/** What the dialog is opened with. */
export interface RfqLineDialogData {
  /** The line to change, or null for a new one. */
  readonly line: RfqLineRow | null;
  /** The IDs the other lines of the RFQ ask to make new items with: two lines cannot make two items with one ID. */
  readonly otherNewItemCodes?: readonly string[];
}

/**
 * The permission to make an item. Procurement keeps items and this screen may not reach into it, so the code is stated here, as the server
 * writes it: a person without it is not offered "Make a new item", and the server refuses it anyway.
 */
export const MAKE_ITEMS_PERMISSION = 'procurement.basic.items.item.create';

/** Letters, digits, hyphens and underscores: what an item ID may be, as the server judges it. */
const ITEM_ID = /^[A-Za-z0-9_-]+$/;
/** A quantity as it is typed: a number with at most three decimals. Twelve digits before the point keep it exact when it is a number. */
const QUANTITY = /^\d{1,12}(\.\d{1,3})?$/;

/** A quantity is a number, with at most three decimals, and more than nothing. */
export const quantity: ValidatorFn = (control): ValidationErrors | null => {
  const text = typeof control.value === 'string' ? control.value.trim() : '';
  if (text === '') {
    return null;
  }
  if (!QUANTITY.test(text)) {
    return { quantityFormat: true };
  }
  return Number(text) > 0 ? null : { quantityZero: true };
};

/** Two scopes ask for the same certificates. */
const sameScope = (one: CertificateScope, other: CertificateScope): boolean => one.itemId === other.itemId && one.productGroupId === other.productGroupId;

const byCode = (one: LineCertificate, other: LineCertificate): number => one.code.localeCompare(other.code, undefined, { sensitivity: 'base' });

const itemCode: ValidatorFn = (control): ValidationErrors | null => {
  const text = typeof control.value === 'string' ? control.value.trim() : '';
  return text === '' || ITEM_ID.test(text) ? null : { itemCode: true };
};

/** A detail needs a label once it has a value; one with neither is left out when the line is saved. */
const labelWhenValue: ValidatorFn = (control): ValidationErrors | null => {
  const value = String(control.parent?.get('value')?.value ?? '');
  return String(control.value ?? '').trim() === '' && value.trim() !== '' ? { required: true } : null;
};

/**
 * The ID to propose for an item that is made with a line: the one the server proposes, or, when another line of the RFQ is already making an item
 * with it, the next number after it that no line is making. An ID that does not end in a number is left as it is.
 */
export function nextFree(code: string, taken: readonly string[]): string {
  const used = new Set(taken.map((each) => each.trim().toLowerCase()));
  const parts = /^(.*?)(\d+)$/.exec(code);
  if (parts === null) {
    return code;
  }

  let number = Number(parts[2]);
  let next = code;
  while (used.has(next.toLowerCase())) {
    number += 1;
    next = `${parts[1]}${String(number).padStart(parts[2].length, '0')}`;
  }
  return next;
}

type DetailGroup = FormGroup<{ label: FormControl<string>; value: FormControl<string> }>;

function detailGroup(label = '', value = ''): DetailGroup {
  const group = new FormGroup({
    label: new FormControl(label, { nonNullable: true, validators: [labelWhenValue, Validators.maxLength(100)] }),
    value: new FormControl(value, { nonNullable: true, validators: [Validators.maxLength(1000)] }),
  });
  // A label is wanted from the moment there is a value to say what it is.
  group.controls.value.valueChanges.subscribe(() => group.controls.label.updateValueAndValidity());
  return group;
}

/** What is known of the suppliers of the item that is chosen: nothing asked yet, asking, or answered (a failure is nothing to say). */
type Asked = { readonly status: 'idle' | 'loading' | 'failed' } | { readonly status: 'ready'; readonly found: SupplierResolution };

/**
 * One line of an RFQ: what the customer asked for, the item it is (one that exists, or one that is made when the RFQ is saved), and the
 * little the customer wrote about it. Its Save puts the line in the table; the RFQ's own Save keeps it.
 *
 * A supplier is shown by its ID and nothing else: who is asked about the item that is chosen is told by IDs, and the line keeps only IDs.
 */
@Component({
  selector: 'erp-rfq-line-dialog',
  imports: [ReactiveFormsModule, Alert, Button, Checkbox, DatePicker, FormGrid, FormModal, FormSection, FormSpan, IconButton, Lookup, MultiSelect, Select, TextInput, Textarea],
  providers: [
    provideValidationMessages({
      quantityFormat: () => 'Enter the quantity as a number with at most three decimals, such as 12.5.',
      quantityZero: () => 'The quantity must be greater than zero.',
      itemCode: () => 'An item ID is letters, digits, hyphens and underscores, with no spaces.',
    }),
  ],
  templateUrl: './rfq-line-dialog.html',
  styleUrl: './rfq-line-dialog.scss',
})
export class RfqLineDialog {
  private readonly api = inject(RfqsApi);
  private readonly manufacturerSearch = inject(ManufacturerSearch);
  private readonly destroyRef = inject(DestroyRef);
  protected readonly data = injectModal<RfqLineDialogData>().data;
  private readonly line = this.data.line;
  private readonly checker = inject(PERMISSION_CHECKER);
  /** The person may make an item: only then is it offered. */
  protected readonly canMakeItems = computed(() => this.checker.can(MAKE_ITEMS_PERMISSION));
  protected readonly maxDetails = MAX_DETAILS;

  protected readonly form = new FormGroup({
    description: new FormControl(this.line?.description ?? '', { nonNullable: true, validators: [requiredText, Validators.maxLength(300)] }),
    quantity: new FormControl(this.line === null ? '' : String(this.line.quantity), { nonNullable: true, validators: [requiredText, quantity] }),
    unitId: new FormControl<number | null>(this.line?.unitId ?? null),
    requiredDate: new FormControl<string | null>(this.line?.requiredDate ?? null),
    customerLineReference: new FormControl(this.line?.customerLineReference ?? '', { nonNullable: true, validators: [Validators.maxLength(20)] }),
    customerMaterialNumber: new FormControl(this.line?.customerMaterialNumber ?? '', { nonNullable: true, validators: [Validators.maxLength(50)] }),
    itemId: new FormControl<number | null>(this.line?.newItem ? null : (this.line?.itemId ?? null)),
    makeNewItem: new FormControl((this.line?.newItem ?? null) !== null, { nonNullable: true }),
    newItemCode: new FormControl(this.line?.newItem?.code ?? '', { nonNullable: true }),
    newItemName: new FormControl(this.line?.newItem?.name ?? '', { nonNullable: true }),
    newItemProductGroupId: new FormControl<number | null>(
      this.line?.newItem?.productGroupId ?? null,
    ),
    newItemManufacturerId: new FormControl<number | null>(
      this.line?.newItem?.manufacturerId ?? null,
    ),
    certificateIds: new FormControl<readonly number[]>((this.line?.certificates ?? []).map((certificate) => certificate.id), { nonNullable: true }),
    specification: new FormControl(this.line?.specification ?? '', {
      nonNullable: true,
      validators: [Validators.maxLength(4000)],
    }),
    manufacturerName: new FormControl(this.line?.manufacturerName ?? '', {
      nonNullable: true,
      validators: [Validators.maxLength(200)],
    }),
    partNumber: new FormControl(this.line?.partNumber ?? '', {
      nonNullable: true,
      validators: [Validators.maxLength(100)],
    }),
    details: new FormArray<DetailGroup>(
      (this.line?.details ?? []).map((detail) => detailGroup(detail.label, detail.value)),
    ),
  });
  protected readonly details = this.form.controls.details;

  private readonly itemChanged = toSignal(this.form.controls.itemId.valueChanges);
  private readonly makingChanged = toSignal(this.form.controls.makeNewItem.valueChanges);
  private readonly detailsChanged = toSignal(this.form.controls.details.valueChanges);
  /** An item is chosen. */
  protected readonly hasItem = computed(() => (this.itemChanged() === undefined ? this.form.controls.itemId.value : this.itemChanged()) !== null);
  /** The line asks for a new item. */
  protected readonly making = computed(() => this.makingChanged() ?? this.form.controls.makeNewItem.value);
  protected readonly detailCount = computed(() => {
    this.detailsChanged();
    return this.details.length;
  });

  // --- the choices ------------------------------------------------------------------------------------------------------------

  private readonly units = signal<readonly UnitChoice[] | null>(null);
  /** Units that are not on offer and are held all the same: the line's own, and the one an item brings. */
  private readonly extraUnits = signal<readonly { readonly id: number; readonly code: string }[]>(
    this.line?.unitId
      ? [{ id: this.line.unitId, code: this.line.unitCode ?? String(this.line.unitId) }]
      : [],
  );
  private readonly groups = signal<readonly ProductGroupChoice[] | null>(null);
  private choicesAsked = false;

  protected readonly unitsLoading = computed(() => this.units() === null);
  protected readonly groupsLoading = computed(() => this.groups() === null);
  /** A unit is chosen by its code, with its name beside it in the list. */
  protected readonly unitOptions = computed<readonly SelectOption<number>[]>(() => {
    const offered = (this.units() ?? []).map((unit) => ({ value: unit.id, label: unit.code, description: unit.name }));
    const held = this.extraUnits().filter((unit) => !offered.some((option) => option.value === unit.id)).map((unit) => ({ value: unit.id, label: unit.code }));
    return [...offered, ...held];
  });
  /** The main groups and sub groups by number; a sub group says, under its label, which main group it belongs to. */
  protected readonly groupOptions = computed<readonly SelectOption<number>[]>(() =>
    (this.groups() ?? []).map((group) => ({
      value: group.id,
      label: `${group.number} — ${group.description}`,
      description:
        group.mainGroup === null
          ? undefined
          : `${group.mainGroup.number} — ${group.mainGroup.description}`,
    })),
  );
  /** A company has thousands of manufacturers, so the new item's Manufacturer asks the server as the person types (by ID, name or other name), and names the one the line holds by its id. */
  protected readonly findManufacturers = this.manufacturerSearch.lookupSearch;
  protected readonly manufacturerName = this.manufacturerSearch.lookupResolve;

  // --- the certificates --------------------------------------------------------------------------------------------------------

  /** Every certificate the window has been told of, by id, so that a chip is never a bare number and the line can name what it asks for. */
  private readonly knownCertificates = new Map<number, LineCertificate>((this.line?.certificates ?? []).map((certificate) => [certificate.id, certificate]));
  /** What the line is about when it is opened, and what it is about now: while they are the same, what the line already asks for is offered again. */
  private readonly firstScope = this.scopeNow();
  private readonly scope = signal<CertificateScope>(this.firstScope);
  /** Null until they have come. */
  private readonly offeredCertificates = signal<readonly CertificateChoice[] | null>(null);
  private certificateRequests = 0;
  private certificatesPending: Promise<void> = Promise.resolve();
  private readonly chosenCertificates = toSignal(this.form.controls.certificateIds.valueChanges, { initialValue: this.form.controls.certificateIds.value });
  /** The codes of certificates taken off the line because the person changed what it is about and they are not for that. */
  protected readonly takenOff = signal<readonly string[]>([]);
  protected readonly certificatesLoading = computed(() => this.offeredCertificates() === null);
  protected readonly certificateOptions = computed<readonly SelectOption<number>[]>(() => {
    const offered = this.offeredCertificates() ?? [];
    const listed = new Set(offered.map((certificate) => certificate.id));
    // What is chosen is listed even when it is not offered (switched off, or for another product), so that it can be seen and taken off.
    const held = sameScope(this.scope(), this.firstScope) ? (this.line?.certificates ?? []) : [];
    const chosen = this.chosenCertificates().flatMap((id) => this.knownCertificates.get(id) ?? []);
    const extra = new Map([...held, ...chosen].filter((certificate) => !listed.has(certificate.id)).map((certificate) => [certificate.id, certificate]));
    return [
      ...offered.map((certificate) => ({ value: certificate.id, label: `${certificate.code} — ${certificate.name}`, description: certificate.description ?? undefined })),
      ...[...extra.values()].map((certificate) => ({
        value: certificate.id,
        label: `${certificate.code} — ${certificate.name}`,
        description: this.offeredCertificates() === null ? undefined : 'No longer offered for this product',
      })),
    ];
  });
  protected readonly certificateHint = computed(() => {
    const scope = this.scope();
    return scope.itemId === undefined && scope.productGroupId === undefined
      ? 'Every certificate, until the line has an item.'
      : 'Those for the groups of this item, and those for every product.';
  });

  /** What the certificates are asked for: the item being made (its group, if it has one), the item chosen, or neither. */
  private scopeNow(): CertificateScope {
    const { itemId, makeNewItem, newItemProductGroupId } = this.form.getRawValue();
    if (makeNewItem) {
      return newItemProductGroupId === null ? {} : { productGroupId: newItemProductGroupId };
    }
    return itemId === null ? {} : { itemId };
  }

  /** Asks for the certificates of a scope. A newer question makes an older answer count for nothing; a change of product takes off what is not for it. */
  private loadCertificates(scope: CertificateScope, changed: boolean): void {
    const request = ++this.certificateRequests;
    this.certificatesPending = firstValueFrom(this.api.certificates(scope)).then(
      (offered) => {
        if (request !== this.certificateRequests) {
          return;
        }
        for (const certificate of offered) {
          this.knownCertificates.set(certificate.id, { id: certificate.id, code: certificate.code, name: certificate.name });
        }
        this.offeredCertificates.set(offered);
        if (changed) {
          this.takeOffWhatIsNotFor(offered);
        }
      },
      () => {
        if (request === this.certificateRequests) {
          this.offeredCertificates.set([]);
        }
      },
    );
  }

  private takeOffWhatIsNotFor(offered: readonly CertificateChoice[]): void {
    const listed = new Set(offered.map((certificate) => certificate.id));
    const control = this.form.controls.certificateIds;
    const gone = control.value.filter((id) => !listed.has(id));
    this.takenOff.set(gone.map((id) => this.knownCertificates.get(id)?.code ?? String(id)).sort());
    if (gone.length > 0) {
      control.setValue(control.value.filter((id) => listed.has(id)));
      control.markAsDirty();
    }
  }

  // --- the item ----------------------------------------------------------------------------------------------------------------

  /** The items the lookup has offered, by id: what is chosen is known by more than its label (its name, its unit). */
  private readonly known = new Map<number, Pick<ItemChoice, 'code' | 'name' | 'unitId' | 'unitCode'>>();
  private readonly asked = signal<Asked>(this.line?.suppliers ? { status: 'ready', found: this.line.suppliers } : { status: 'idle' });
  private requests = 0;
  /** What the line says of the manufacturer has changed since it was asked who the line goes to. */
  private stale = false;
  private pending: Promise<void> = Promise.resolve();

  /** Items that go with what was typed: the lookup asks the server, and remembers what it was told. */
  protected readonly findItems: LookupSearch<number> = (term) =>
    this.api.findItems(term).pipe(
      map((items) =>
        items.map((item): LookupOption<number> => {
          this.known.set(item.id, item);
          return { value: item.id, label: `${item.code} — ${item.name}` };
        }),
      ),
    );

  /** The label of the item the line already has, which needs no search. */
  protected readonly itemLabel: LookupResolve<number> = (id) => {
    const held = this.known.get(id);
    return of(held === undefined ? null : { value: id, label: `${held.code} — ${held.name}` });
  };

  /** Who is asked about the item that is chosen, in words: by ID and name, and where they were found. */
  protected readonly askedOf = computed(() => {
    const state = this.asked();
    if (state.status === 'loading') {
      return 'Looking for suppliers…';
    }
    if (state.status !== 'ready') {
      return '';
    }
    const { basis, suppliers } = state.found;
    return suppliers.length === 0
      ? 'No supplier found. Name one on the item, or name its manufacturer on this line.'
      : `Asked of: ${suppliers.map(supplierLabel).join('; ')}${basis === null ? '' : ` — ${BASIS_WORDS[basis]}`}`;
  });

  /** Whether the ID in the box is the one the application proposed. */
  private readonly proposed = signal<string | null>(null);
  protected readonly codeHint = computed(() => (this.proposed() ? 'The next free number. You can change it.' : 'Up to 30 letters, digits, hyphens or underscores.'));

  constructor() {
    const line = this.line;
    if (line !== null && line.itemId !== null && line.itemCode !== null) {
      this.known.set(line.itemId, { code: line.itemCode, name: line.itemName ?? '', unitId: line.unitId, unitCode: line.unitCode });
    }

    this.api
      .units()
      .pipe(
        catchError(() => of<readonly UnitChoice[]>([])),
        takeUntilDestroyed(this.destroyRef),
      )
      .subscribe((units) => this.units.set(units));

    // Choosing an item says who is asked about it, and fills in what the line has not got.
    this.form.controls.itemId.valueChanges.pipe(takeUntilDestroyed()).subscribe((id) => this.itemChosen(id));

    // The manufacturer the line names decides who is asked before the item does, so a change of it asks again, once the person stops typing.
    let named = this.namedManufacturer().join();
    merge(this.form.controls.manufacturerName.valueChanges, this.details.valueChanges)
      .pipe(
        filter(() => this.namedManufacturer().join() !== named),
        tap(() => {
          named = this.namedManufacturer().join();
          this.stale = this.form.controls.itemId.value !== null;
        }),
        debounceTime(400),
        takeUntilDestroyed(),
      )
      .subscribe(() => this.askIfStale());

    this.form.controls.makeNewItem.valueChanges.pipe(takeUntilDestroyed()).subscribe((making) => this.newItemAsked(making, true));
    if (this.form.controls.makeNewItem.value) {
      this.newItemAsked(true, false);
    }

    // The certificates on offer follow what the line is about: its item, or the group of the item it makes.
    this.loadCertificates(this.firstScope, false);
    merge(this.form.controls.itemId.valueChanges, this.form.controls.makeNewItem.valueChanges, this.form.controls.newItemProductGroupId.valueChanges)
      .pipe(takeUntilDestroyed())
      .subscribe(() => {
        const scope = this.scopeNow();
        if (!sameScope(scope, this.scope())) {
          this.scope.set(scope);
          this.takenOff.set([]);
          this.loadCertificates(scope, true);
        }
      });
  }

  // --- what happens when ------------------------------------------------------------------------------------------------------

  /** An item was chosen, or taken away. */
  private itemChosen(id: number | null): void {
    this.askAbout(id);
    const item = id === null ? undefined : this.known.get(id);
    if (item === undefined) {
      return;
    }

    // What the line has not got, the item has: its name for a description, its unit.
    const description = this.form.controls.description;
    if (description.value.trim() === '' && item.name.trim() !== '') {
      description.setValue(item.name.trim().slice(0, 300));
    }
    const unit = this.form.controls.unitId;
    if (unit.value === null && item.unitId !== null) {
      if (!this.unitOptions().some((option) => option.value === item.unitId)) {
        this.extraUnits.update((units) => [...units, { id: item.unitId as number, code: item.unitCode ?? String(item.unitId) }]);
      }
      unit.setValue(item.unitId);
    }
  }

  /** The box "Make a new item for this line" was ticked or cleared. */
  private newItemAsked(making: boolean, fillIn: boolean): void {
    const { itemId, newItemCode, newItemName } = this.form.controls;
    newItemCode.setValidators(making ? [requiredText, Validators.maxLength(30), itemCode] : []);
    newItemName.setValidators(making ? [requiredText, Validators.maxLength(200)] : []);
    newItemCode.updateValueAndValidity({ emitEvent: false });
    newItemName.updateValueAndValidity({ emitEvent: false });

    // A line names an item or asks for a new one, never both: the lookup waits while the box is ticked.
    if (making) {
      itemId.disable({ emitEvent: false });
      this.loadChoices();
    } else {
      itemId.enable({ emitEvent: false });
    }

    if (making && fillIn) {
      if (newItemName.pristine && newItemName.value === '') {
        newItemName.setValue(this.form.controls.description.value.trim().slice(0, 200));
      }
      if (newItemCode.pristine && newItemCode.value === '') {
        this.proposeCode();
      }
    }
  }

  /** What the line says of the manufacturer: its name, and what its "Manufacturer number" detail says. */
  private namedManufacturer(): readonly [string | null, string | null] {
    const number = this.details.getRawValue().find((detail) => detail.label.trim().toLowerCase() === 'manufacturer number')?.value ?? '';
    return [textOrNull(this.form.controls.manufacturerName.value), textOrNull(number)];
  }

  /** Asks again who the line goes to when what it says of the manufacturer has changed since. */
  private askIfStale(): void {
    if (this.stale) {
      this.askAbout(this.form.controls.itemId.value);
    }
  }

  /** Who an enquiry for the item goes to. A newer question makes an older answer count for nothing. */
  private askAbout(itemId: number | null): void {
    const request = ++this.requests;
    this.stale = false;
    if (itemId === null) {
      this.asked.set({ status: 'idle' });
      this.pending = Promise.resolve();
      return;
    }

    this.asked.set({ status: 'loading' });
    this.pending = firstValueFrom(this.api.suppliersOfItem(itemId, ...this.namedManufacturer())).then(
      (found) => {
        if (request === this.requests) {
          this.asked.set({ status: 'ready', found: namesOnly(found) });
        }
      },
      () => {
        // A person who may not look at items' suppliers is told nothing of them, and the line shows a dash.
        if (request === this.requests) {
          this.asked.set({ status: 'failed' });
        }
      },
    );
  }

  /** The groups a new item can have, asked for the first time one is wanted. */
  private loadChoices(): void {
    if (this.choicesAsked) {
      return;
    }

    this.choicesAsked = true;
    this.api
      .productGroups()
      .pipe(
        catchError(() => of<readonly ProductGroupChoice[]>([])),
        takeUntilDestroyed(this.destroyRef),
      )
      .subscribe((groups) => this.groups.set(groups));
  }

  /** Fills in the next free item ID, unless the person has typed one meanwhile. */
  private proposeCode(): void {
    this.api
      .nextItemCode()
      .pipe(
        catchError(() => of(null)),
        takeUntilDestroyed(this.destroyRef),
      )
      .subscribe((code) => {
        const control = this.form.controls.newItemCode;
        if (code !== null && control.pristine && control.value === '') {
          control.setValue(nextFree(code, this.data.otherNewItemCodes ?? []));
          this.proposed.set(code);
        }
      });
  }

  // --- the details --------------------------------------------------------------------------------------------------------------

  protected addDetail(): void {
    if (this.details.length < MAX_DETAILS) {
      this.details.push(detailGroup());
      this.details.markAsDirty();
    }
  }

  protected removeDetail(index: number): void {
    this.details.removeAt(index);
    this.details.markAsDirty();
  }

  // --- saving ---------------------------------------------------------------------------------------------------------------------

  protected readonly save = async (value: ReturnType<typeof this.form.getRawValue>): Promise<FormSaveResult<RfqLineRow>> => {
    const making = value.makeNewItem;
    const code = value.newItemCode.trim();

    // Two lines cannot make two items with one ID: the second would be refused, and a person is told before, beside the box.
    if (making && (this.data.otherNewItemCodes ?? []).some((other) => other.trim().toLowerCase() === code.toLowerCase())) {
      return { ok: false, fieldErrors: { newItemCode: ['Another line of this RFQ already makes an item with this ID.'] } };
    }

    // What the item's suppliers are, as far as they are known by now, goes with the line, for the table to show.
    this.askIfStale();
    await this.pending;
    // Changing what the line is about can take certificates off it: what is saved is what is chosen once that is done.
    await this.certificatesPending;
    const certificates = this.form.controls.certificateIds.value.map((id) => this.knownCertificates.get(id) ?? { id, code: String(id), name: '' }).sort(byCode);
    const state = this.asked();
    const itemId = making ? null : value.itemId;
    const item = itemId === null ? undefined : this.known.get(itemId);
    const unitId = value.unitId;

    return {
      ok: true,
      value: {
        id: this.line?.id ?? null,
        customerLineReference: textOrNull(value.customerLineReference),
        itemId,
        itemCode: item?.code ?? null,
        itemName: item?.name ?? null,
        newItem: making
          ? {
              code,
              name: value.newItemName.trim().replace(/\s+/g, ' '),
              productGroupId: value.newItemProductGroupId,
              manufacturerId: value.newItemManufacturerId,
            }
          : null,
        customerMaterialNumber: textOrNull(value.customerMaterialNumber),
        description: value.description.trim(),
        quantity: Number(value.quantity.trim()),
        unitId,
        unitCode: unitId === null ? null : (this.unitOptions().find((option) => option.value === unitId)?.label ?? null),
        requiredDate: value.requiredDate,
        specification: textOrNull(value.specification),
        manufacturerName: textOrNull(value.manufacturerName),
        partNumber: textOrNull(value.partNumber),
        details: value.details
          .map((detail) => ({ label: detail.label.trim(), value: detail.value.trim() }))
          .filter((detail) => detail.label !== '' || detail.value !== ''),
        certificates,
        suppliers: itemId !== null && state.status === 'ready' ? state.found : null,
      },
    };
  };
}
