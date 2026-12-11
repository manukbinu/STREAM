import { Component, DestroyRef, computed, effect, inject, signal } from '@angular/core';
import { takeUntilDestroyed, toSignal } from '@angular/core/rxjs-interop';
import { FormControl, FormGroup, ReactiveFormsModule, Validators } from '@angular/forms';
import { CountryDirectory, CurrencyRates, EmirateDirectory } from '@erp/core';
import { requiredText, saveRecord, textOrNull, trimmed } from '@erp/core/records';
import {
  FormGrid,
  FormModal,
  FormSpan,
  ImageUpload,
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
import { catchError, of } from 'rxjs';
import { OPERATIONS_PERMISSIONS } from '../permissions';
import { sayAboveTheForm } from '../record-parts/above-the-form';
import { fileRefusal } from '../record-parts/file-refusal';
import { RecordContacts } from '../record-parts/record-contacts';
import { RecordDocuments } from '../record-parts/record-documents';
import { injectRecordPicture } from '../record-parts/record-picture';
import { RecordTerms } from '../record-parts/record-terms';
import type { ContactRow, DocumentRow } from '../record-parts/record-rows';
import type { CustomerDetail, CustomerInput } from './customer-models';
import { CustomersApi } from './customers-api';

/** Letters, digits, hyphens and underscores: what a customer ID may be, as the server judges it. */
const CUSTOMER_ID = /^[A-Za-z0-9_-]+$/;
const EMIRATES = 'AE';
/** The parts of the form that are tables: what the server says about one of them is said above the form. */
const TABLES = ['termIds', 'contacts', 'documents', 'pictureFileId'] as const;

/** The fields of the first two tabs, for marking a tab when one of them is wrong. */
const DETAIL_FIELDS = ['taxNumber', 'accountNumber'] as const;
const CONTACT_FIELDS = ['phone', 'mobile', 'email', 'fax', 'website', 'poBox', 'address'] as const;

/**
 * A customer: its ID, name and status above five tabs, which are its details, how to reach it, its points of contact, its terms and conditions and its documents. The currency and
 * its rate are shown from the country and are not saved with the customer.
 */
@Component({
  selector: 'erp-customer-form',
  imports: [
    ReactiveFormsModule,
    RecordContacts,
    RecordDocuments,
    RecordTerms,
    FormGrid,
    FormModal,
    FormSpan,
    ImageUpload,
      Select,
    Switch,
    Tab,
    TabContent,
    Tabs,
    TextInput,
    Textarea,
  ],
  templateUrl: './customer-form.html',
  styleUrl: './customer-form.scss',
})
export class CustomerForm {
  private readonly api = inject(CustomersApi);
  private readonly permissions = inject(PERMISSION_CHECKER);
  private readonly countries = inject(CountryDirectory);
  private readonly rates = inject(CurrencyRates);
  private readonly destroyRef = inject(DestroyRef);
  protected readonly emirates = inject(EmirateDirectory);
  protected readonly context = injectRecordModal<CustomerDetail, CustomerDetail>();

  protected readonly record = this.context.record;
  protected readonly viewing = this.context.mode === 'view';
  protected readonly canEdit = computed(() => this.permissions.can(OPERATIONS_PERMISSIONS.customer.edit));
  protected readonly successMessage = this.context.mode === 'create' ? 'Customer added.' : 'Customer saved.';
  protected readonly tab = signal<string | null>('details');

  protected readonly form = new FormGroup({
    code: new FormControl('', { nonNullable: true, validators: [requiredText, Validators.maxLength(30), trimmed(Validators.pattern(CUSTOMER_ID))] }),
    name: new FormControl('', { nonNullable: true, validators: [requiredText, Validators.maxLength(200)] }),
    isActive: new FormControl(true, { nonNullable: true }),
    inactiveReason: new FormControl('', { nonNullable: true }),
    taxNumber: new FormControl('', { nonNullable: true, validators: [Validators.maxLength(30)] }),
    countryCode: new FormControl<string | null>(EMIRATES, { nonNullable: true }),
    emirateCode: new FormControl<string | null>(null),
    paymentScheduleId: new FormControl<number | null>(null),
    termIds: new FormControl<readonly number[]>([], { nonNullable: true }),
    accountNumber: new FormControl('', { nonNullable: true, validators: [Validators.maxLength(50)] }),
    phone: new FormControl('', { nonNullable: true, validators: [Validators.maxLength(40)] }),
    mobile: new FormControl('', { nonNullable: true, validators: [Validators.maxLength(40)] }),
    email: new FormControl('', { nonNullable: true, validators: [trimmed(Validators.email), Validators.maxLength(254)] }),
    fax: new FormControl('', { nonNullable: true, validators: [Validators.maxLength(40)] }),
    website: new FormControl('', { nonNullable: true, validators: [Validators.maxLength(200)] }),
    poBox: new FormControl('', { nonNullable: true, validators: [Validators.maxLength(20)] }),
    address: new FormControl('', { nonNullable: true, validators: [Validators.maxLength(500)] }),
    pictureFileId: new FormControl<number | null>(null),
    /** A picture that has been chosen and not sent yet. */
    picture: new FormControl<File | null>(null),
    contacts: new FormControl<readonly ContactRow[]>([], { nonNullable: true }),
    documents: new FormControl<readonly DocumentRow[]>([], { nonNullable: true }),
  });

  private readonly isActive = toSignal(this.form.controls.isActive.valueChanges);
  private readonly countryCode = toSignal(this.form.controls.countryCode.valueChanges);
  private readonly contactsChanged = toSignal(this.form.controls.contacts.valueChanges);
  private readonly documentsChanged = toSignal(this.form.controls.documents.valueChanges);
  private readonly termsChanged = toSignal(this.form.controls.termIds.valueChanges);
  private readonly formEvents = toSignal(this.form.events);

  protected readonly inactive = computed(() => !(this.isActive() ?? this.form.controls.isActive.value));
  private readonly country = computed(() => {
    const changed = this.countryCode();
    return changed === undefined ? this.form.controls.countryCode.value : changed;
  });
  protected readonly inEmirates = computed(() => this.country() === EMIRATES);
  protected readonly contacts = computed(() => this.contactsChanged() ?? this.form.controls.contacts.value);
  protected readonly documents = computed(() => this.documentsChanged() ?? this.form.controls.documents.value);
  protected readonly termIds = computed(() => this.termsChanged() ?? this.form.controls.termIds.value);
  protected readonly documentTypes = toSignal(this.api.documentTypes().pipe(catchError(() => of([]))), { initialValue: [] });

  protected readonly pictureBox = injectRecordPicture(
    this.record?.picture && !this.record.isDeleted ? this.api.pictureUrl(this.record.id) : null,
    (file) => this.api.upload('picture', file),
  );
  protected readonly uploadDocument = (file: File) => this.api.upload('document', file);
  /** Where the file of a saved document is read from. Only a saved customer is given it. */
  protected readonly documentFileUrl = (documentId: number): string => this.api.documentFileUrl(this.record?.id ?? 0, documentId);

  /** Shown, never saved: they follow the country. */
  protected readonly currency = new FormControl('', { nonNullable: true });
  protected readonly currentRate = new FormControl('', { nonNullable: true });

  protected readonly detailsInvalid = computed(() => this.anyWrong(DETAIL_FIELDS));
  protected readonly contactInvalid = computed(() => this.anyWrong(CONTACT_FIELDS));

  protected readonly countryOptions = computed(() => this.countries.options(this.record?.countryCode ?? null));

  private readonly schedules = toSignal(this.api.paymentSchedules().pipe(catchError(() => of([]))), { initialValue: [] });
  protected readonly offeredTerms = toSignal(this.api.terms().pipe(catchError(() => of([]))), { initialValue: [] });

  /** What is offered, and the one the customer already has even if it is no longer offered. */
  protected readonly scheduleOptions = computed<readonly SelectOption<number>[]>(() => {
    const options = this.schedules().map((schedule) => ({ value: schedule.id, label: schedule.name }));
    const held = this.record;
    return held?.paymentScheduleId && !options.some((option) => option.value === held.paymentScheduleId)
      ? [...options, { value: held.paymentScheduleId, label: held.paymentSchedule ?? '' }]
      : options;
  });

  private readonly lastCode = signal<string | null>(null);
  protected readonly codeHint = computed(() => (this.lastCode() ? `The last one used is ${this.lastCode()}.` : 'Such as SED-C001.'));

  constructor() {
    this.countries.reload();
    this.rates.reload();

    effect(() => {
      const code = this.countries.currencyOf(this.country());
      this.currency.setValue(code || '—');
      this.currentRate.setValue(this.rates.inAed(code) || '—');
    });

    // A reason is asked for, and required, only while the customer is not active.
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
        taxNumber: record.taxNumber ?? '',
        countryCode: record.countryCode,
        emirateCode: record.emirateCode,
        paymentScheduleId: record.paymentScheduleId,
        termIds: record.terms.map((terms) => terms.id),
        accountNumber: record.accountNumber ?? '',
        phone: record.phone ?? '',
        mobile: record.mobile ?? '',
        email: record.email ?? '',
        fax: record.fax ?? '',
        website: record.website ?? '',
        poBox: record.poBox ?? '',
        address: record.address ?? '',
        pictureFileId: record.picture?.id ?? null,
        contacts: record.contacts,
        documents: record.documents,
      });
    } else {
      this.showLastCode();
    }
  }

  /** After Save and New the form starts over, on its first tab, and says the ID that has just been used. */
  protected onSaved(): void {
    if (this.context.mode === 'create') {
      this.tab.set('details');
      this.showLastCode();
    }
  }

  /** The last ID used, which helps in choosing the next one. */
  private showLastCode(): void {
    this.api
      .lastCode()
      .pipe(
        catchError(() => of(null)),
        takeUntilDestroyed(this.destroyRef),
      )
      .subscribe((code) => this.lastCode.set(code));
  }

  private anyWrong(fields: readonly (typeof DETAIL_FIELDS | typeof CONTACT_FIELDS)[number][]): boolean {
    this.formEvents();
    return fields.some((name) => this.form.controls[name].touched && this.form.controls[name].invalid);
  }

  protected setContacts(contacts: readonly ContactRow[]): void {
    this.form.controls.contacts.setValue(contacts);
    this.form.controls.contacts.markAsDirty();
  }

  protected setDocuments(documents: readonly DocumentRow[]): void {
    this.form.controls.documents.setValue(documents);
    this.form.controls.documents.markAsDirty();
  }

  protected setTerms(termIds: readonly number[]): void {
    this.form.controls.termIds.setValue(termIds);
    this.form.controls.termIds.markAsDirty();
  }

  protected removePicture(): void {
    this.pictureBox.forget();
    this.form.controls.pictureFileId.setValue(null);
    this.form.controls.pictureFileId.markAsDirty();
  }

  protected readonly save = async (value: ReturnType<typeof this.form.getRawValue>): Promise<FormSaveResult<CustomerDetail>> => {
    let pictureFileId = value.pictureFileId;
    if (value.picture !== null) {
      try {
        pictureFileId = await this.pictureBox.send(value.picture);
      } catch (error) {
        return { ok: false, fieldErrors: { picture: [fileRefusal(error)] } };
      }
    }

    const input: CustomerInput = {
      code: value.code.trim(),
      name: value.name.trim(),
      isActive: value.isActive,
      inactiveReason: value.isActive ? null : textOrNull(value.inactiveReason),
      taxNumber: textOrNull(value.taxNumber),
      countryCode: value.countryCode,
      emirateCode: value.countryCode === EMIRATES ? value.emirateCode : null,
      paymentScheduleId: value.paymentScheduleId,
      termIds: value.termIds,
      accountNumber: textOrNull(value.accountNumber),
      phone: textOrNull(value.phone),
      mobile: textOrNull(value.mobile),
      fax: textOrNull(value.fax),
      email: textOrNull(value.email),
      website: textOrNull(value.website),
      poBox: textOrNull(value.poBox),
      address: textOrNull(value.address),
      pictureFileId,
      contacts: value.contacts.map(({ id, name, number, designation, email }) => ({ id, name, number, designation, email })),
      documents: value.documents.map((document) => ({
        id: document.id,
        documentTypeId: document.documentTypeId,
        expiryDate: document.expiryDate,
        fileId: document.file.id,
        remarks: document.remarks,
      })),
    };

    const record = this.record;
    const result = await saveRecord(record === null ? this.api.create(input) : this.api.update(record.id, { ...input, version: record.version }), {
      'customer.code_taken': 'code',
    });
    return sayAboveTheForm(result, TABLES);
  };
}
