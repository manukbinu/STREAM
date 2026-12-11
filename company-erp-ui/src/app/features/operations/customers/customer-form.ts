import { Component, DestroyRef, computed, effect, inject, signal } from '@angular/core';
import { toSignal } from '@angular/core/rxjs-interop';
import { FormControl, FormGroup, ReactiveFormsModule, Validators } from '@angular/forms';
import { ApiError, CountryDirectory, CurrencyRates, EmirateDirectory, FileDownloads } from '@erp/core';
import { requiredText, saveRecord, textOrNull, trimmed } from '@erp/core/records';
import {
  FormGrid,
  FormModal,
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
  type FormSaveResult,
  type SelectOption,
} from '@erp/ui';
import { catchError, firstValueFrom, of } from 'rxjs';
import { OPERATIONS_PERMISSIONS } from '../permissions';
import { CustomerContacts } from './customer-contacts';
import { CustomerDocuments } from './customer-documents';
import type { CustomerContact, CustomerDetail, CustomerDocument, CustomerInput } from './customer-models';
import { CustomersApi } from './customers-api';

/** Letters, digits, hyphens and underscores: what a customer ID may be, as the server judges it. */
const CUSTOMER_ID = /^[A-Za-z0-9_-]+$/;
const EMIRATES = 'AE';

/** The fields of the Customer Details tab, for marking the tab when one of them is wrong. */
const DETAIL_FIELDS = ['taxNumber', 'accountNumber', 'phone', 'mobile', 'email', 'fax', 'website', 'poBox', 'address'] as const;

/**
 * A customer: its ID, name and status above three tabs, which are its details, its points of contact and its documents. The currency and
 * its rate are shown from the country and are not saved with the customer.
 */
@Component({
  selector: 'erp-customer-form',
  imports: [
    ReactiveFormsModule,
    CustomerContacts,
    CustomerDocuments,
    FormGrid,
    FormModal,
    FormSpan,
    ImageUpload,
    MultiSelect,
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
  private readonly downloads = inject(FileDownloads);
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
    contacts: new FormControl<readonly CustomerContact[]>([], { nonNullable: true }),
    documents: new FormControl<readonly CustomerDocument[]>([], { nonNullable: true }),
  });

  private readonly isActive = toSignal(this.form.controls.isActive.valueChanges);
  private readonly countryCode = toSignal(this.form.controls.countryCode.valueChanges);
  private readonly contactsChanged = toSignal(this.form.controls.contacts.valueChanges);
  private readonly documentsChanged = toSignal(this.form.controls.documents.valueChanges);
  private readonly formEvents = toSignal(this.form.events);

  protected readonly inactive = computed(() => !(this.isActive() ?? this.form.controls.isActive.value));
  private readonly country = computed(() => {
    const changed = this.countryCode();
    return changed === undefined ? this.form.controls.countryCode.value : changed;
  });
  protected readonly inEmirates = computed(() => this.country() === EMIRATES);
  protected readonly contacts = computed(() => this.contactsChanged() ?? this.form.controls.contacts.value);
  protected readonly documents = computed(() => this.documentsChanged() ?? this.form.controls.documents.value);
  protected readonly documentTypes = toSignal(this.api.documentTypes().pipe(catchError(() => of([]))), { initialValue: [] });

  /** The saved picture, fetched with the person's token and shown from memory. */
  protected readonly pictureUrl = signal<string | null>(null);
  /** The id each chosen picture was given, so that a Save that is tried again does not send it again. */
  private readonly sent = new WeakMap<File, number>();

  /** Shown, never saved: they follow the country. */
  protected readonly currency = new FormControl('', { nonNullable: true });
  protected readonly currentRate = new FormControl('', { nonNullable: true });

  protected readonly detailsInvalid = computed(() => {
    this.formEvents();
    return DETAIL_FIELDS.some((name) => this.form.controls[name].touched && this.form.controls[name].invalid);
  });

  protected readonly countryOptions = computed(() => this.countries.options(this.record?.countryCode ?? null));

  private readonly schedules = toSignal(this.api.paymentSchedules().pipe(catchError(() => of([]))), { initialValue: [] });
  private readonly terms = toSignal(this.api.terms().pipe(catchError(() => of([]))), { initialValue: [] });

  /** What is offered, and the one the customer already has even if it is no longer offered. */
  protected readonly scheduleOptions = computed<readonly SelectOption<number>[]>(() => {
    const options = this.schedules().map((schedule) => ({ value: schedule.id, label: schedule.name }));
    const held = this.record;
    return held?.paymentScheduleId && !options.some((option) => option.value === held.paymentScheduleId)
      ? [...options, { value: held.paymentScheduleId, label: held.paymentSchedule ?? '' }]
      : options;
  });
  protected readonly termOptions = computed<readonly SelectOption<number>[]>(() => {
    const options = this.terms().map((terms) => ({ value: terms.id, label: terms.title }));
    const missing = (this.record?.terms ?? []).filter((held) => !options.some((option) => option.value === held.id));
    return [...options, ...missing.map((held) => ({ value: held.id, label: held.title }))];
  });

  protected readonly lastCode = toSignal(
    this.context.mode === 'create' ? this.api.lastCode().pipe(catchError(() => of(null))) : of(null),
    { initialValue: null },
  );
  protected readonly codeHint = computed(() => (this.lastCode() ? `The last one used is ${this.lastCode()}.` : 'Such as SED-C001.'));

  constructor() {
    this.countries.reload();
    this.rates.reload();
    void this.showSavedPicture();
    inject(DestroyRef).onDestroy(() => this.forgetPicture());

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
    }
  }

  protected setContacts(contacts: readonly CustomerContact[]): void {
    this.form.controls.contacts.setValue(contacts);
    this.form.controls.contacts.markAsDirty();
  }

  protected setDocuments(documents: readonly CustomerDocument[]): void {
    this.form.controls.documents.setValue(documents);
    this.form.controls.documents.markAsDirty();
  }

  protected removePicture(): void {
    this.forgetPicture();
    this.form.controls.pictureFileId.setValue(null);
    this.form.controls.pictureFileId.markAsDirty();
  }

  private async showSavedPicture(): Promise<void> {
    const record = this.record;
    if (record?.picture == null || record.isDeleted) {
      return;
    }

    try {
      const picture = await this.downloads.read(this.api.pictureUrl(record.id));
      this.pictureUrl.set(URL.createObjectURL(picture));
    } catch {
      // The rest of the customer is still there to work with.
      this.pictureUrl.set(null);
    }
  }

  private forgetPicture(): void {
    const url = this.pictureUrl();
    if (url !== null) {
      URL.revokeObjectURL(url);
      this.pictureUrl.set(null);
    }
  }

  private async send(picture: File): Promise<number> {
    const known = this.sent.get(picture);
    if (known !== undefined) {
      return known;
    }

    const stored = await firstValueFrom(this.api.upload('picture', picture));
    this.sent.set(picture, stored.id);
    return stored.id;
  }

  protected readonly save = async (value: ReturnType<typeof this.form.getRawValue>): Promise<FormSaveResult<CustomerDetail>> => {
    let pictureFileId = value.pictureFileId;
    if (value.picture !== null) {
      try {
        pictureFileId = await this.send(value.picture);
      } catch (error) {
        const failure = ApiError.from(error);
        return { ok: false, fieldErrors: { picture: [failure.fieldErrors['file']?.[0] ?? failure.message] } };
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
    return saveRecord(record === null ? this.api.create(input) : this.api.update(record.id, { ...input, version: record.version }), {
      'customer.code_taken': 'code',
    });
  };
}
