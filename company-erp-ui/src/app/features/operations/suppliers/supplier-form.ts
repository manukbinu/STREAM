import { Component, DestroyRef, computed, effect, inject, signal } from '@angular/core';
import { takeUntilDestroyed, toSignal } from '@angular/core/rxjs-interop';
import { FormControl, FormGroup, ReactiveFormsModule, Validators } from '@angular/forms';
import { CountryDirectory, CurrencyRates, EmirateDirectory, ManufacturerSearch } from '@erp/core';
import { requiredText, saveRecord, textOrNull, trimmed } from '@erp/core/records';
import {
  Alert,
  DatePicker,
  FormGrid,
  FormModal,
  FormSection,
  FormSpan,
  ImageUpload,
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
  localDate,
  type FormSaveResult,
  type SelectOption,
} from '@erp/ui';
import { catchError, combineLatest, debounceTime, distinctUntilChanged, map, of, startWith, switchMap } from 'rxjs';
import { OPERATIONS_PERMISSIONS } from '../permissions';
import { sayAboveTheForm } from '../record-parts/above-the-form';
import { fileRefusal } from '../record-parts/file-refusal';
import { RecordContacts } from '../record-parts/record-contacts';
import { RecordDocuments } from '../record-parts/record-documents';
import { injectRecordPicture } from '../record-parts/record-picture';
import { RecordTerms } from '../record-parts/record-terms';
import type { ContactRow, DocumentRow } from '../record-parts/record-rows';
import { BankAccounts } from './bank-accounts';
import type { BankAccount, SupplierDetail, SupplierDuplicate, SupplierInput, SupplierItem, SupplyChoice } from './supplier-models';
import { NAME_ITEMS_PERMISSION, SupplierItems } from './supplier-items';
import { SuppliersApi } from './suppliers-api';

/** Letters, digits, hyphens and underscores: what a supplier ID may be, as the server judges it. */
const SUPPLIER_ID = /^[A-Za-z0-9_-]+$/;
const EMIRATES = 'AE';
/** How long after the last key press the other suppliers are asked about. */
const TYPING_PAUSE_MS = 400;

/** The fields of the two tabs that have fields, for marking a tab when one of them is wrong. */
const DETAIL_FIELDS = ['taxNumber', 'tradeLicenceNumber', 'countryCode', 'emirateCode', 'paymentScheduleId'] as const;
const CONTACT_FIELDS = ['location', 'poBox', 'mobile', 'phone', 'email', 'website', 'fax', 'address'] as const;

/** The two lists of the Supplies tab, for marking the tab when the server refuses one of them. */
const SUPPLY_FIELDS = ['manufacturerIds', 'productGroupIds'] as const;

/**
 * What the product groups list offers: what is on offer, and what the supplier already deals in even if it is no longer offered (a product group that a supplier deals
 * in is switched off, never deleted). The held ones say so beside their name. The manufacturers are not held here: there are thousands, so that list asks the
 * server as the person types.
 */
function offeredAndHeld(offered: readonly SupplyChoice[], held: readonly SupplyChoice[]): readonly SelectOption<number>[] {
  const options: SelectOption<number>[] = offered.map((choice) => ({ value: choice.id, label: choice.name }));
  const switchedOff = held.filter((choice) => !offered.some((each) => each.id === choice.id));
  return [...options, ...switchedOff.map((choice) => ({ value: choice.id, label: choice.name, description: 'Switched off' }))];
}

/** The parts of the form that are tables: what the server says about one of them is said above the form. */
const TABLES = ['bankAccounts', 'termIds', 'contacts', 'documents', 'pictureFileId', 'itemIds'] as const;

/**
 * A supplier: its ID, name, status and the date it is active from above seven tabs, the last of which says which manufacturers and product
 * groups it deals in, and which items it is named for. The currency and its rate are shown from the country and are not saved with the supplier.
 */
@Component({
  selector: 'erp-supplier-form',
  imports: [
    ReactiveFormsModule,
    Alert,
    BankAccounts,
    DatePicker,
    FormGrid,
    FormModal,
    FormSection,
    FormSpan,
    ImageUpload,
    MultiSelect,
    RecordContacts,
    RecordDocuments,
    Select,
    RecordTerms,
    SupplierItems,
    Switch,
    Tab,
    TabContent,
    Tabs,
    TextInput,
    Textarea,
  ],
  templateUrl: './supplier-form.html',
  styleUrl: './supplier-form.scss',
})
export class SupplierForm {
  private readonly api = inject(SuppliersApi);
  private readonly permissions = inject(PERMISSION_CHECKER);
  private readonly countries = inject(CountryDirectory);
  private readonly rates = inject(CurrencyRates);
  private readonly destroyRef = inject(DestroyRef);
  protected readonly emirates = inject(EmirateDirectory);
  /** What "Manufacturers it deals in" asks as the person types: the options of its list are whatever the server answers. */
  protected readonly findManufacturers = inject(ManufacturerSearch).selectSearch;
  protected readonly context = injectRecordModal<SupplierDetail, SupplierDetail>();

  protected readonly record = this.context.record;
  protected readonly viewing = this.context.mode === 'view';
  protected readonly canEdit = computed(() => this.permissions.can(OPERATIONS_PERMISSIONS.supplier.edit));
  protected readonly successMessage = this.context.mode === 'create' ? 'Supplier added.' : 'Supplier saved.';
  protected readonly tab = signal<string | null>('details');

  protected readonly form = new FormGroup({
    code: new FormControl('', { nonNullable: true, validators: [requiredText, Validators.maxLength(30), trimmed(Validators.pattern(SUPPLIER_ID))] }),
    name: new FormControl('', { nonNullable: true, validators: [requiredText, Validators.maxLength(200)] }),
    isActive: new FormControl(true, { nonNullable: true }),
    inactiveReason: new FormControl('', { nonNullable: true }),
    activeFrom: new FormControl<string | null>(localDate(new Date()), { nonNullable: true, validators: [Validators.required] }),
    taxNumber: new FormControl('', { nonNullable: true, validators: [Validators.maxLength(30)] }),
    tradeLicenceNumber: new FormControl('', { nonNullable: true, validators: [Validators.maxLength(50)] }),
    countryCode: new FormControl<string | null>(EMIRATES, { nonNullable: true }),
    emirateCode: new FormControl<string | null>(null),
    paymentScheduleId: new FormControl<number | null>(null),
    supplierCategoryId: new FormControl<number | null>(null),
    location: new FormControl('', { nonNullable: true, validators: [Validators.maxLength(100)] }),
    poBox: new FormControl('', { nonNullable: true, validators: [Validators.maxLength(20)] }),
    mobile: new FormControl('', { nonNullable: true, validators: [Validators.maxLength(40)] }),
    phone: new FormControl('', { nonNullable: true, validators: [Validators.maxLength(40)] }),
    email: new FormControl('', { nonNullable: true, validators: [trimmed(Validators.email), Validators.maxLength(254)] }),
    website: new FormControl('', { nonNullable: true, validators: [Validators.maxLength(200)] }),
    fax: new FormControl('', { nonNullable: true, validators: [Validators.maxLength(40)] }),
    address: new FormControl('', { nonNullable: true, validators: [Validators.maxLength(500)] }),
    pictureFileId: new FormControl<number | null>(null),
    /** A picture that has been chosen and not sent yet. */
    picture: new FormControl<File | null>(null),
    bankAccounts: new FormControl<readonly BankAccount[]>([], { nonNullable: true }),
    termIds: new FormControl<readonly number[]>([], { nonNullable: true }),
    contacts: new FormControl<readonly ContactRow[]>([], { nonNullable: true }),
    documents: new FormControl<readonly DocumentRow[]>([], { nonNullable: true }),
    manufacturerIds: new FormControl<readonly number[]>([], { nonNullable: true }),
    productGroupIds: new FormControl<readonly number[]>([], { nonNullable: true }),
    /** The items the supplier is named for, with their ID and name, which is what the table shows. Saved as their ids. */
    items: new FormControl<readonly SupplierItem[]>([], { nonNullable: true }),
  });

  private readonly isActive = toSignal(this.form.controls.isActive.valueChanges);
  private readonly countryCode = toSignal(this.form.controls.countryCode.valueChanges);
  private readonly bankChanged = toSignal(this.form.controls.bankAccounts.valueChanges);
  private readonly termsChanged = toSignal(this.form.controls.termIds.valueChanges);
  private readonly contactsChanged = toSignal(this.form.controls.contacts.valueChanges);
  private readonly documentsChanged = toSignal(this.form.controls.documents.valueChanges);
  private readonly manufacturersChanged = toSignal(this.form.controls.manufacturerIds.valueChanges);
  private readonly groupsChanged = toSignal(this.form.controls.productGroupIds.valueChanges);
  private readonly itemsChanged = toSignal(this.form.controls.items.valueChanges);
  private readonly formEvents = toSignal(this.form.events);

  protected readonly inactive = computed(() => !(this.isActive() ?? this.form.controls.isActive.value));
  private readonly country = computed(() => {
    const changed = this.countryCode();
    return changed === undefined ? this.form.controls.countryCode.value : changed;
  });
  protected readonly inEmirates = computed(() => this.country() === EMIRATES);
  protected readonly bankAccounts = computed(() => this.bankChanged() ?? this.form.controls.bankAccounts.value);
  protected readonly termIds = computed(() => this.termsChanged() ?? this.form.controls.termIds.value);
  protected readonly contacts = computed(() => this.contactsChanged() ?? this.form.controls.contacts.value);
  protected readonly documents = computed(() => this.documentsChanged() ?? this.form.controls.documents.value);
  protected readonly items = computed(() => this.itemsChanged() ?? this.form.controls.items.value);
  /** Whether the person may change which items the supplier is named for: the list is the items' own, so it takes the right to change items. */
  protected readonly canNameItems = computed(() => this.permissions.can(NAME_ITEMS_PERMISSION));
  protected readonly itemsDescription = computed(() => {
    const said =
      "The same list as the suppliers named in each item's window. An item that names suppliers is asked of those suppliers only. What this supplier is approved for on each item is shown here and changed in the item's window.";
    return this.viewing || this.canNameItems() ? said : `${said} You may not change it: that takes the right to change items.`;
  });
  /** How many manufacturers, product groups and items the supplier deals in or is named for, for the tab's badge. */
  protected readonly supplies = computed(
    () =>
      (this.manufacturersChanged() ?? this.form.controls.manufacturerIds.value).length +
      (this.groupsChanged() ?? this.form.controls.productGroupIds.value).length +
      this.items().length,
  );

  protected readonly pictureBox = injectRecordPicture(
    this.record?.picture && !this.record.isDeleted ? this.api.pictureUrl(this.record.id) : null,
    (file) => this.api.upload('picture', file),
  );
  protected readonly uploadDocument = (file: File) => this.api.upload('document', file);
  /** Where the file of a saved document is read from. Only a saved supplier is given it. */
  protected readonly documentFileUrl = (documentId: number): string => this.api.documentFileUrl(this.record?.id ?? 0, documentId);

  /** Shown, never saved: they follow the country. */
  protected readonly currency = new FormControl('', { nonNullable: true });
  protected readonly currentRate = new FormControl('', { nonNullable: true });

  protected readonly detailsInvalid = computed(() => this.anyWrong(DETAIL_FIELDS));
  protected readonly contactInvalid = computed(() => this.anyWrong(CONTACT_FIELDS));
  protected readonly suppliesInvalid = computed(() => this.anyWrong(SUPPLY_FIELDS));

  protected readonly countryOptions = computed(() => this.countries.options(this.record?.countryCode ?? null));
  protected readonly documentTypes = toSignal(this.api.documentTypes().pipe(catchError(() => of([]))), { initialValue: [] });
  protected readonly offeredTerms = toSignal(this.api.terms().pipe(catchError(() => of([]))), { initialValue: [] });
  private readonly categories = toSignal(this.api.supplierCategories().pipe(catchError(() => of([]))), { initialValue: [] });
  private readonly schedules = toSignal(this.api.paymentSchedules().pipe(catchError(() => of([]))), { initialValue: [] });
  /** What the manufacturers the supplier already deals in are called, as the server wrote them ("ID · name"): the chips are drawn from this, with nothing asked. */
  protected readonly heldManufacturers: readonly SelectOption<number>[] = (this.record?.manufacturers ?? []).map((choice) => ({ value: choice.id, label: choice.name }));
  // Null until it has come. What the supplier already deals in is named from its own record meanwhile, so a bare number is never shown.
  private readonly productGroups = toSignal(
    this.api.productGroups().pipe(catchError(() => of([]))),
    { initialValue: null },
  );
  protected readonly productGroupsLoading = computed(() => this.productGroups() === null);
  protected readonly productGroupOptions = computed(() =>
    offeredAndHeld(this.productGroups() ?? [], this.record?.productGroups ?? []),
  );

  /** The active categories as "code — name", and the one the supplier already has even if it is no longer offered. */
  protected readonly categoryOptions = computed<readonly SelectOption<number>[]>(() => {
    const options = this.categories().map((category) => ({ value: category.id, label: `${category.code} — ${category.name}` }));
    const held = this.record;
    return held?.supplierCategoryId && !options.some((option) => option.value === held.supplierCategoryId)
      ? [...options, { value: held.supplierCategoryId, label: held.supplierCategory ?? 'Supplier category' }]
      : options;
  });

  /** What is offered, and the one the supplier already has even if it is no longer offered. */
  protected readonly scheduleOptions = computed<readonly SelectOption<number>[]>(() => {
    const options = this.schedules().map((schedule) => ({ value: schedule.id, label: schedule.name }));
    const held = this.record;
    return held?.paymentScheduleId && !options.some((option) => option.value === held.paymentScheduleId)
      ? [...options, { value: held.paymentScheduleId, label: held.paymentSchedule ?? '' }]
      : options;
  });

  /** Whether the ID in the box is the one the application proposed. */
  private readonly proposed = signal<string | null>(null);
  protected readonly codeHint = computed(() => (this.proposed() ? 'The next free number. You can change it.' : 'Such as SED-S001.'));

  /** Other suppliers with the TRN or trade licence number that is typed: a warning, which does not stop Save. */
  protected readonly duplicates = toSignal(
    combineLatest([
      this.form.controls.taxNumber.valueChanges.pipe(startWith(this.form.controls.taxNumber.value)),
      this.form.controls.tradeLicenceNumber.valueChanges.pipe(startWith(this.form.controls.tradeLicenceNumber.value)),
    ]).pipe(
      debounceTime(TYPING_PAUSE_MS),
      map(([tax, licence]) => [tax.trim(), licence.trim()] as const),
      distinctUntilChanged(([tax, licence], [nextTax, nextLicence]) => tax === nextTax && licence === nextLicence),
      switchMap(([tax, licence]) =>
        this.viewing || (!tax && !licence)
          ? of<readonly SupplierDuplicate[]>([])
          : this.api.duplicates(tax, licence, this.record?.id ?? null).pipe(catchError(() => of<readonly SupplierDuplicate[]>([]))),
      ),
    ),
    { initialValue: [] },
  );

  constructor() {
    this.countries.reload();
    this.rates.reload();

    effect(() => {
      const code = this.countries.currencyOf(this.country());
      this.currency.setValue(code || '—');
      this.currentRate.setValue(this.rates.inAed(code) || '—');
    });

    // A reason is asked for, and required, only while the supplier is not active.
    effect(() => {
      const reason = this.form.controls.inactiveReason;
      reason.setValidators(this.inactive() ? [requiredText, Validators.maxLength(500)] : []);
      reason.updateValueAndValidity();
    });

    if (this.record !== null) {
      const record = this.record;
      this.form.patchValue({
        code: record.code,
        name: record.name,
        isActive: record.isActive,
        inactiveReason: record.inactiveReason ?? '',
        activeFrom: record.activeFrom,
        taxNumber: record.taxNumber ?? '',
        tradeLicenceNumber: record.tradeLicenceNumber ?? '',
        countryCode: record.countryCode,
        emirateCode: record.emirateCode,
        paymentScheduleId: record.paymentScheduleId,
        supplierCategoryId: record.supplierCategoryId ?? null,
        location: record.location ?? '',
        poBox: record.poBox ?? '',
        mobile: record.mobile ?? '',
        phone: record.phone ?? '',
        email: record.email ?? '',
        website: record.website ?? '',
        fax: record.fax ?? '',
        address: record.address ?? '',
        pictureFileId: record.picture?.id ?? null,
        bankAccounts: record.bankAccounts,
        termIds: record.terms.map((terms) => terms.id),
        contacts: record.contacts,
        documents: record.documents,
        manufacturerIds: record.manufacturerIds,
        productGroupIds: record.productGroupIds,
        items: record.items,
      });
    } else {
      this.proposeCode();
    }
  }

  protected sameAs(other: SupplierDuplicate): string {
    return [other.sameTaxNumber ? 'TRN number' : '', other.sameTradeLicenceNumber ? 'trade licence number' : ''].filter(Boolean).join(' and ');
  }

  protected setBankAccounts(accounts: readonly BankAccount[]): void {
    this.form.controls.bankAccounts.setValue(accounts);
    this.form.controls.bankAccounts.markAsDirty();
  }

  protected setTerms(termIds: readonly number[]): void {
    this.form.controls.termIds.setValue(termIds);
    this.form.controls.termIds.markAsDirty();
  }

  protected setContacts(contacts: readonly ContactRow[]): void {
    this.form.controls.contacts.setValue(contacts);
    this.form.controls.contacts.markAsDirty();
  }

  protected setDocuments(documents: readonly DocumentRow[]): void {
    this.form.controls.documents.setValue(documents);
    this.form.controls.documents.markAsDirty();
  }

  protected setItems(items: readonly SupplierItem[]): void {
    this.form.controls.items.setValue(items);
    this.form.controls.items.markAsDirty();
  }

  protected removePicture(): void {
    this.pictureBox.forget();
    this.form.controls.pictureFileId.setValue(null);
    this.form.controls.pictureFileId.markAsDirty();
  }

  /** After Save and New the form starts over, on its first tab, and the next supplier gets the next number. */
  protected onSaved(): void {
    if (this.context.mode === 'create') {
      this.tab.set('details');
      // The form is reset just after this: the number goes in once it has been.
      queueMicrotask(() => this.proposeCode());
    }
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

  protected readonly save = async (value: ReturnType<typeof this.form.getRawValue>): Promise<FormSaveResult<SupplierDetail>> => {
    let pictureFileId = value.pictureFileId;
    if (value.picture !== null) {
      try {
        pictureFileId = await this.pictureBox.send(value.picture);
      } catch (error) {
        return { ok: false, fieldErrors: { picture: [fileRefusal(error)] } };
      }
    }

    const input: SupplierInput = {
      code: value.code.trim(),
      name: value.name.trim(),
      isActive: value.isActive,
      inactiveReason: value.isActive ? null : textOrNull(value.inactiveReason),
      activeFrom: value.activeFrom,
      taxNumber: textOrNull(value.taxNumber),
      tradeLicenceNumber: textOrNull(value.tradeLicenceNumber),
      countryCode: value.countryCode,
      emirateCode: value.countryCode === EMIRATES ? value.emirateCode : null,
      paymentScheduleId: value.paymentScheduleId,
      supplierCategoryId: value.supplierCategoryId,
      location: textOrNull(value.location),
      poBox: textOrNull(value.poBox),
      mobile: textOrNull(value.mobile),
      phone: textOrNull(value.phone),
      email: textOrNull(value.email),
      website: textOrNull(value.website),
      fax: textOrNull(value.fax),
      address: textOrNull(value.address),
      pictureFileId,
      bankAccounts: value.bankAccounts,
      termIds: value.termIds,
      contacts: value.contacts.map(({ id, name, number, designation, email }) => ({ id, name, number, designation, email })),
      documents: value.documents.map((document) => ({
        id: document.id,
        documentTypeId: document.documentTypeId,
        expiryDate: document.expiryDate,
        fileId: document.file.id,
        remarks: document.remarks,
      })),
      // Both lists are always sent: left out, the server keeps the ones it has, and an empty one takes them all away.
      manufacturerIds: value.manufacturerIds,
      productGroupIds: value.productGroupIds,
      // The items are the items' own list, so a person who may not change items leaves it out (the server keeps it, and refuses a change to it).
      ...(this.canNameItems() ? { itemIds: value.items.map((item) => item.id) } : {}),
    };

    const record = this.record;
    const result = await saveRecord(record === null ? this.api.create(input) : this.api.update(record.id, { ...input, version: record.version }), {
      'supplier.code_taken': 'code',
    });
    return sayAboveTheForm(result, TABLES);
  };
}
