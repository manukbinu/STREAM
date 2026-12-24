import { Component, afterNextRender, inject, signal } from '@angular/core';
import { FormControl, ReactiveFormsModule, Validators } from '@angular/forms';
import { Observable, map, switchMap, throwError, timer } from 'rxjs';
import {
  Button,
  Card,
  Checkbox,
  Switch,
  FileUpload,
  ImageUpload,
  FormGrid,
  FormSection,
  FormSpan,
  Lookup,
  ModalService,
  MultiSelect,
  PasswordInput,
  Radio,
  RadioGroup,
  SegmentedControl,
  TextInput,
  Textarea,
  type ControlSize,
  type IconName,
  type LookupOption,
  type RadioOption,
  type SegmentedOption,
  type SelectOption,
  type TextInputType,
} from '@erp/ui';
import { KitCompanyForm, type CompanyValue, type DemoFormData } from './forms-demo-form';

/** How a demonstration control starts: what it holds, and what has already happened to it. */
interface Start {
  readonly required?: boolean;
  /** The person has been there already, so what is wrong shows. */
  readonly touched?: boolean;
  readonly disabled?: boolean;
  /** An error the server gave. */
  readonly server?: string;
}

/**
 * What the server said is put on a control after the form has bound it, as it is in a real form: binding validates the control
 * again, which would wipe an error set before. `KitFormsSection` applies these once it has rendered.
 */
const serverErrors: [FormControl, string][] = [];

/** A file that is chosen already, for the demonstrations: its name and its weight are what the control shows. */
function sampleFile(name: string, bytes: number): File {
  return new File([new ArrayBuffer(bytes)], name);
}

function control<T>(value: T, { required, touched, disabled, server }: Start = {}): FormControl<T> {
  const created = new FormControl<T>(value, { nonNullable: true, validators: required ? [Validators.required] : [] });
  if (server) {
    serverErrors.push([created as FormControl, server]);
  }
  if (touched) {
    created.markAsTouched();
  }
  if (disabled) {
    created.disable();
  }
  return created;
}

interface TextCase {
  readonly label: string;
  readonly control: FormControl<string>;
  readonly hint?: string;
  readonly placeholder?: string;
  readonly icon?: IconName;
  readonly type?: TextInputType;
  readonly size?: ControlSize;
  readonly readonly?: boolean;
}

interface PasswordCase {
  readonly label: string;
  readonly control: FormControl<string>;
  readonly hint?: string;
  readonly autocomplete?: string;
  readonly readonly?: boolean;
}

interface CheckboxCase {
  readonly label: string;
  readonly control: FormControl<boolean>;
  readonly hint?: string;
  readonly size?: ControlSize;
  readonly readonly?: boolean;
}

type Mode = 'light' | 'dark' | 'system';
type Level = 'full' | 'reduced' | 'off';

const MODES: readonly SegmentedOption<Mode>[] = [
  { value: 'light', label: 'Light', icon: 'sun' },
  { value: 'dark', label: 'Dark', icon: 'moon' },
  { value: 'system', label: 'Match my device', icon: 'monitor' },
];
const LEVELS: readonly SegmentedOption<Level>[] = [
  { value: 'full', label: 'Full' },
  { value: 'reduced', label: 'Reduced' },
  { value: 'off', label: 'Off' },
];
const LEVELS_WITH_ONE_OFF: readonly SegmentedOption<Level>[] = [LEVELS[0], { ...LEVELS[1], disabled: true }, LEVELS[2]];

const CHANNELS: readonly RadioOption<string>[] = [
  { value: 'email', label: 'Email', description: 'A summary every morning.' },
  { value: 'push', label: 'Push', description: 'As things happen, on the devices you use.' },
  { value: 'none', label: 'Nothing', description: 'You will have to look.' },
];
const CHANNELS_WITH_ONE_OFF: readonly RadioOption<string>[] = [CHANNELS[0], { ...CHANNELS[1], disabled: true }, CHANNELS[2]];

const COLOURS: readonly RadioOption<string>[] = [
  { value: 'blue', label: 'Blue', color: '#2563eb' },
  { value: 'indigo', label: 'Indigo', color: '#4f46e5' },
  { value: 'violet', label: 'Violet', color: '#7c3aed' },
  { value: 'teal', label: 'Teal', color: '#0d9488' },
  { value: 'green', label: 'Green', color: '#15803d' },
  { value: 'amber', label: 'Amber', color: '#f59e0b' },
  { value: 'rose', label: 'Rose', color: '#e11d48' },
  { value: 'white', label: 'White', color: '#ffffff' },
  { value: 'black', label: 'Black', color: '#111827' },
];

const ROLES: readonly SelectOption<number>[] = [
  { value: 1, label: 'Administrator', description: 'Everything, in every module' },
  { value: 2, label: 'Purchasing officer', description: 'Raises and approves purchase orders' },
  { value: 3, label: 'Accountant', description: 'Posts and reconciles' },
  { value: 4, label: 'Viewer', description: 'Reads, never changes' },
  { value: 5, label: 'Auditor', description: 'Not available in this plan', disabled: true },
];

const BRANCH_NAMES = [
  'Head Office',
  'Dubai Marina',
  'Abu Dhabi',
  'Sharjah',
  'Riyadh',
  'Jeddah',
  'Doha',
  'Kuwait City',
  'Muscat',
  'Manama',
  'Mumbai',
  'Delhi',
  'Singapore',
  'London',
];
const BRANCHES: readonly SelectOption<number>[] = BRANCH_NAMES.map((label, index) => ({ value: index + 1, label }));
const ALL_BRANCHES = BRANCHES.map((branch) => branch.value);

const STATUSES: readonly SelectOption<number>[] = [
  { value: 1, label: 'Active' },
  { value: 2, label: 'Inactive' },
  { value: 3, label: 'Deleted' },
];

const LONG_OFFICES: readonly SelectOption<number>[] = [
  { value: 1, label: 'Gulf Horizon Logistics and Trading International Limited, Northern Emirates and Sultanate of Oman' },
  { value: 2, label: 'Short' },
  { value: 3, label: 'Another office with a name that is a good deal longer than the width of the control' },
];

const SUPPLIER_NAMES = [
  'Acme Industrial Supplies',
  'Acme Logistics',
  'Atlas Packaging',
  'Bluewater Chemicals',
  'Cedar Office Products',
  'Crescent Steel Works',
  'Desert Rose Catering',
  'Gulf Horizon Logistics',
  'Harbour Freight Services',
  'Horizon Printing House',
  'Indus Textiles',
  'Jebel Ali Cold Storage',
  'Keystone Fasteners',
  'Lotus Electrical',
  'Northwind Trading',
  'Oasis Water Systems',
  'Pearl Stationery',
  'Quayside Marine',
  'Riyadh Safety Equipment',
  'Summit Tools',
];
const SUPPLIERS: readonly LookupOption<number>[] = SUPPLIER_NAMES.map((label, index) => ({
  value: index + 1,
  label,
  description: ['Dubai', 'Riyadh', 'Mumbai', 'Doha'][index % 4],
}));

const matches = (term: string): readonly LookupOption<number>[] =>
  SUPPLIERS.filter((supplier) => supplier.label.toLowerCase().includes(term.trim().toLowerCase())).slice(0, 8);

/** Manufacturers, by an ID and a name: a list too long to hold, which a multi-select asks the server for. Made up. */
const MAKER_NAMES = [
  'Acme Fasteners',
  'Atlas Valves',
  'Bluewater Pumps',
  'Carrier Cooling',
  'Cedar Gaskets',
  'Crescent Bearings',
  'Delta Flow Controls',
  'Gulf Compressors',
  'Harbour Hose',
  'Horizon Filters',
  'Indus Couplings',
  'Keystone Seals',
  'Lotus Cables',
  'Northwind Motors',
  'Oasis Strainers',
  'Quayside Gauges',
  'Summit Actuators',
  'Zeta Valves',
];
const MAKERS: readonly SelectOption<number>[] = MAKER_NAMES.map((name, index) => ({
  value: index + 1,
  label: `${29010400 + index} · ${name}`,
  description: ['AE', 'DE', 'IT', 'US'][index % 4],
}));
/** How many a server answers at most. */
const MAKERS_AT_A_TIME = 8;

const findMakers = (term: string): readonly SelectOption<number>[] =>
  MAKERS.filter((maker) => maker.label.toLowerCase().includes(term.trim().toLowerCase())).slice(0, MAKERS_AT_A_TIME);

interface ServerMultiCase {
  readonly label: string;
  readonly control: FormControl<readonly number[]>;
  /** What the screen knows the values it holds are called. */
  readonly held: readonly SelectOption<number>[];
  readonly hint?: string;
  readonly readonly?: boolean;
}

interface MultiCase {
  readonly label: string;
  readonly control: FormControl<readonly number[]>;
  readonly options?: readonly SelectOption<number>[];
  readonly hint?: string;
  readonly readonly?: boolean;
  readonly narrow?: boolean;
  readonly searchable?: boolean;
}

interface LookupCase {
  readonly label: string;
  readonly control: FormControl<number | null>;
  readonly hint?: string;
  readonly readonly?: boolean;
  readonly icon?: IconName;
  readonly clearable?: boolean;
}

/**
 * The UI kit's "forms" cards: every component of the shared library's forms group in every variant and state. Owned by that group;
 * the page (ui-kit.html) only places it.
 *
 * Hover and the focus ring cannot be shown on a still page: press Tab to see the ring, and point at a field to see its hover. The
 * "Invalid" fields are real controls that were touched with an error, so what they show is what a form shows after a failed Save.
 */
@Component({
  selector: 'erp-kit-forms',
  imports: [ReactiveFormsModule, Button, Card, Checkbox, Switch, FileUpload, ImageUpload, FormGrid, FormSection, FormSpan, Lookup, MultiSelect, PasswordInput, Radio, RadioGroup, SegmentedControl, TextInput, Textarea],
  templateUrl: './forms-section.html',
  styleUrl: './forms-section.scss',
})
export class KitFormsSection {
  private readonly modals = inject(ModalService);

  constructor() {
    afterNextRender(() => {
      for (const [target, message] of serverErrors.splice(0)) {
        target.setErrors({ server: message });
        target.markAsTouched();
      }
    });
  }

  // --- text input ---
  protected readonly textStates: readonly TextCase[] = [
    { label: 'Company name', control: control(''), placeholder: 'Northwind Trading' },
    { label: 'Registered name', control: control('Northwind Trading LLC') },
    { label: 'Code', control: control(''), hint: 'Short and unique, for example NWT.' },
    { label: 'Tax number', control: control('', { required: true }), hint: 'Required: the mark is not read out, the word is.' },
    { label: 'Search', control: control(''), icon: 'search', placeholder: 'Search companies' },
    { label: 'Contact email', control: control('accounts@northwind.example'), type: 'email', icon: 'user' },
    { label: 'Billing name', control: control('', { required: true, touched: true }) },
    { label: 'Username', control: control('ada', { server: 'That username is taken.', touched: true }) },
    { label: 'Phone', control: control('+971 4 555 0100', { disabled: true }) },
    { label: 'Country', control: control('United Arab Emirates'), readonly: true },
    { label: 'Fax', control: control(''), readonly: true },
    {
      label: 'A label long enough that it has to wrap when the column is narrow',
      control: control('A value that is longer than the field is wide, so that it scrolls inside it instead of breaking the layout'),
      hint: 'And a hint of the same kind: long enough to take a second line in a narrow column.',
    },
  ];
  protected readonly textSizes: readonly TextCase[] = [
    { label: 'Small', control: control('sm'), size: 'sm' },
    { label: 'Medium', control: control('md'), size: 'md' },
    { label: 'Large', control: control('lg'), size: 'lg' },
  ];
  protected readonly textTypes: readonly TextCase[] = [
    { label: 'Email', control: control(''), type: 'email', placeholder: 'name@example.com' },
    { label: 'Telephone', control: control(''), type: 'tel', placeholder: '+971 4 555 0100' },
    { label: 'Web address', control: control(''), type: 'url', placeholder: 'https://example.com' },
  ];

  // --- password input ---
  protected readonly passwordStates: readonly PasswordCase[] = [
    { label: 'Password', control: control('') },
    { label: 'Password with a value', control: control('correct horse battery') },
    { label: 'New password', control: control(''), autocomplete: 'new-password', hint: 'Choose a long one you do not use anywhere else.' },
    { label: 'Confirm password', control: control('', { required: true, touched: true }) },
    { label: 'Old password', control: control('hunter2', { disabled: true }) },
    { label: 'Current password', control: control('hunter2'), readonly: true },
  ];

  // --- checkbox ---
  protected readonly uploads = {
    document: new FormControl<File | null>(null),
    picture: new FormControl<File | null>(null),
    several: new FormControl<readonly File[] | null>(null),
    full: new FormControl<readonly File[] | null>([sampleFile('Enquiry 2026-0012.pdf', 482_000), sampleFile('Quantities.xlsx', 21_500)]),
    required: control<readonly File[] | null>(null, { required: true, touched: true }),
    readonly: new FormControl<readonly File[] | null>([sampleFile('Enquiry 2026-0012.pdf', 482_000)]),
  };

  protected readonly switches = {
    on: new FormControl(true, { nonNullable: true }),
    off: new FormControl(false, { nonNullable: true }),
    readonly: new FormControl(true, { nonNullable: true }),
    disabled: new FormControl({ value: false, disabled: true }, { nonNullable: true }),
  };

  protected readonly checkboxStates: readonly CheckboxCase[] = [
    { label: 'Remember me on this computer', control: control(false) },
    { label: 'Active', control: control(true), hint: 'An inactive company cannot be chosen at sign-in.' },
    { label: 'I accept the terms', control: new FormControl(false, { nonNullable: true, validators: [Validators.requiredTrue] }) },
    { label: 'Send me the summary', control: (() => { const c = new FormControl(false, { nonNullable: true, validators: [Validators.requiredTrue] }); c.markAsTouched(); return c; })() },
    { label: 'Disabled, off', control: control(false, { disabled: true }) },
    { label: 'Disabled, on', control: control(true, { disabled: true }) },
    { label: 'Read-only, on', control: control(true), readonly: true },
    { label: 'Read-only, off', control: control(false), readonly: true },
    { label: 'A label that is long enough to wrap onto a second line when the column is narrow, which the box stays beside', control: control(true) },
  ];
  protected readonly checkboxSizes: readonly CheckboxCase[] = [
    { label: 'Small', control: control(true), size: 'sm' },
    { label: 'Medium', control: control(true), size: 'md' },
    { label: 'Large', control: control(true), size: 'lg' },
  ];
  protected readonly indeterminate = signal(true);
  protected readonly selectAll = control(false);

  // --- segmented control ---
  protected readonly modes = MODES;
  protected readonly levels = LEVELS;
  protected readonly levelsWithOneOff = LEVELS_WITH_ONE_OFF;
  protected readonly mode = signal<Mode | null>('dark');
  protected readonly iconMode = signal<Mode | null>('light');
  protected readonly level = signal<Level | null>('reduced');
  protected readonly requiredLevel = (() => {
    const c = new FormControl<Level | null>(null, { validators: [Validators.required] });
    c.markAsTouched();
    return c;
  })();
  protected readonly disabledMode = control<Mode | null>('dark', { disabled: true });
  protected readonly readonlyMode = control<Mode | null>('system');
  protected readonly emptyReadonly = control<Mode | null>(null);

  // --- radio group ---
  protected readonly channels = CHANNELS;
  protected readonly channelsWithOneOff = CHANNELS_WITH_ONE_OFF;
  protected readonly colours = COLOURS;
  protected readonly channel = signal<string | null>('push');
  protected readonly colour = signal<string | null>('teal');
  protected readonly requiredChannel = (() => {
    const c = new FormControl<string | null>(null, { validators: [Validators.required] });
    c.markAsTouched();
    return c;
  })();
  protected readonly requiredColour = (() => {
    const c = new FormControl<string | null>(null, { validators: [Validators.required] });
    c.markAsTouched();
    return c;
  })();
  protected readonly disabledChannel = control<string | null>('email', { disabled: true });
  protected readonly disabledColour = control<string | null>('blue', { disabled: true });
  protected readonly readonlyChannel = control<string | null>('email');
  protected readonly readonlyColour = control<string | null>('rose');

  // --- text area ---
  protected readonly notes = control('', {});
  protected readonly counted = control('Twelve chars');
  protected readonly invalidNotes = control('', { required: true, touched: true });
  protected readonly disabledNotes = control('Not editable now.\nIt has two lines.', { disabled: true });
  protected readonly readonlyNotes = control('Delivered to the loading bay.\nCall the foreman on arrival.\nNo deliveries on Fridays.');

  // --- multi-select ---
  protected readonly roles = ROLES;
  protected readonly makers = MAKERS;
  protected readonly branches = BRANCHES;
  protected readonly statuses = STATUSES;
  protected readonly multiStates: readonly MultiCase[] = [
    { label: 'Roles', control: control<readonly number[]>([]), hint: 'What the user may do.' },
    { label: 'Roles, some chosen', control: control<readonly number[]>([1, 3]) },
    { label: 'Roles, required', control: control<readonly number[]>([], { required: true }), hint: 'Required: at least one.' },
    { label: 'Roles, left empty', control: control<readonly number[]>([], { required: true, touched: true }) },
    { label: 'Roles, refused by the server', control: control<readonly number[]>([2], { server: 'An administrator needs a second role.', touched: true }) },
    { label: 'Roles, disabled', control: control<readonly number[]>([2, 4], { disabled: true }) },
    { label: 'Roles, read-only', control: control<readonly number[]>([1, 2, 3]), readonly: true },
    { label: 'Roles, read-only and empty', control: control<readonly number[]>([]), readonly: true },
    { label: 'A role that has since been deleted', control: control<readonly number[]>([2, 99]), hint: 'The value is kept and shown as it is, so it can be seen and taken away.' },
    { label: 'A role that cannot be changed', control: control<readonly number[]>([4, 5]), hint: 'The Auditor option is switched off, so its chip has no way out.' },
    { label: 'Branches, more than fit', control: control<readonly number[]>(ALL_BRANCHES), options: BRANCHES, narrow: true, hint: 'The ones that do not fit are "+N more".' },
    { label: 'Offices with long names', control: control<readonly number[]>([1, 2, 3]), options: LONG_OFFICES, narrow: true, hint: 'Cut with an ellipsis; the tooltip has the whole name.' },
  ];
  // --- multi-select that asks the server ---
  /** A server that takes its time, as one does: what is asked comes back half a second later. */
  protected readonly findManufacturers = (term: string): Observable<readonly SelectOption<number>[]> => timer(500).pipe(map(() => findMakers(term)));
  /** One that fails the first time it is asked, and answers when it is asked again: the list says so, and offers to try again. */
  private askedMakers = 0;
  protected readonly findManufacturersAfterAFailure = (term: string): Observable<readonly SelectOption<number>[]> =>
    this.askedMakers++ === 0 ? timer(400).pipe(switchMap(() => throwError(() => new Error('The server did not answer.')))) : timer(400).pipe(map(() => findMakers(term)));
  protected readonly findNoManufacturers = (): Observable<readonly SelectOption<number>[]> => timer(300).pipe(map(() => []));
  protected readonly serverMultiStates: readonly ServerMultiCase[] = [
    { label: 'Manufacturers', control: control<readonly number[]>([]), held: [], hint: 'Open it, or type: the server is asked, and answers eight at most.' },
    { label: 'Manufacturers, some chosen', control: control<readonly number[]>([3, 15]), held: [MAKERS[2], MAKERS[14]], hint: 'What is held is named by `chosenOptions`, with no question asked.' },
    { label: 'A manufacturer nothing names', control: control<readonly number[]>([3, 404]), held: [MAKERS[2]], hint: 'The value is kept and shown as it is, so it can be seen and taken away.' },
    { label: 'Manufacturers, read-only', control: control<readonly number[]>([1, 2]), held: [MAKERS[0], MAKERS[1]], readonly: true },
  ];
  protected readonly makersAfterAFailure = control<readonly number[]>([]);
  protected readonly makersNothing = control<readonly number[]>([]);
  protected readonly makersInOrder = control<readonly number[]>([18, 1]);

  protected failMakersAgain(): void {
    this.askedMakers = 0;
  }

  protected readonly searchable = control<readonly number[]>([2, 11]);
  protected readonly withButtons = control<readonly number[]>([1]);
  protected readonly withoutButtons = control<readonly number[]>([1]);
  protected readonly searchedAndAll = control<readonly number[]>([]);
  protected readonly atMostThree = control<readonly number[]>([2, 4]);
  protected readonly loadingRoles = control<readonly number[]>([2, 3]);
  protected readonly noRoles = control<readonly number[]>([]);
  protected readonly loading = signal(true);
  protected readonly multiSmall = control<readonly number[]>([1, 2]);
  protected readonly multiMedium = control<readonly number[]>([1, 2]);
  protected readonly multiLarge = control<readonly number[]>([1, 2]);
  // The pill, held in signals: no form is needed for a control that only reports a choice.
  protected readonly statusFilter = signal<readonly number[] | null>([1]);
  protected readonly branchFilter = signal<readonly number[] | null>([1, 2, 3]);
  protected readonly roleFilter = signal<readonly number[] | null>([]);
  protected readonly pillReadonly = signal<readonly number[] | null>([2, 4]);
  protected readonly pillDisabled = signal<readonly number[] | null>([]);

  // --- lookup ---
  /** A server that takes its time, as one does: what is asked comes back half a second later. */
  protected readonly findSuppliers = (term: string): Observable<readonly LookupOption<number>[]> => timer(500).pipe(map(() => matches(term)));
  protected readonly supplierById = (id: number): Observable<LookupOption<number> | null> => timer(300).pipe(map(() => SUPPLIERS.find((supplier) => supplier.value === id) ?? null));
  /** One that is slow for short words and quick for long ones, so that the answers come back in the wrong order, and the lookup is not fooled. */
  protected readonly findOutOfOrder = (term: string): Observable<readonly LookupOption<number>[]> => timer(Math.max(200, 1800 - term.length * 500)).pipe(map(() => matches(term)));
  /** One that fails the first time it is asked, and answers when it is asked again: the list says so, and offers to try again. */
  private asked = 0;
  protected readonly findAfterAFailure = (term: string): Observable<readonly LookupOption<number>[]> =>
    this.asked++ === 0
      ? timer(400).pipe(switchMap(() => throwError(() => new Error('The server did not answer.'))))
      : timer(400).pipe(map(() => matches(term)));
  protected readonly findNothing = (): Observable<readonly LookupOption<number>[]> => timer(300).pipe(map(() => []));
  protected readonly findAlwaysFails = (): Observable<readonly LookupOption<number>[]> => throwError(() => new Error('The server is away.'));
  protected readonly lookupStates: readonly LookupCase[] = [
    { label: 'Supplier', control: control<number | null>(null), hint: 'Type a few letters: the server is asked once you stop.' },
    { label: 'Supplier, already chosen', control: control<number | null>(7), hint: 'The label of the value comes from `resolve`, with no search.' },
    { label: 'Supplier, required', control: control<number | null>(null, { required: true }) },
    { label: 'Supplier, left empty', control: control<number | null>(null, { required: true, touched: true }) },
    { label: 'Supplier, refused by the server', control: control<number | null>(3, { server: 'This supplier is blocked.', touched: true }) },
    { label: 'Supplier, with an icon', control: control<number | null>(null), icon: 'building' },
    { label: 'Supplier, not clearable', control: control<number | null>(2), clearable: false },
    { label: 'Supplier, disabled', control: control<number | null>(5, { disabled: true }) },
    { label: 'Supplier, read-only', control: control<number | null>(8), readonly: true },
    { label: 'Supplier, read-only and empty', control: control<number | null>(null), readonly: true },
  ];
  protected readonly twoLetters = control<number | null>(null);
  protected readonly outOfOrder = control<number | null>(null);
  protected readonly afterAFailure = control<number | null>(null);
  protected readonly nothing = control<number | null>(null);
  protected readonly alwaysFails = control<number | null>(null);
  protected readonly unknownValue = control<number | null>(404);

  protected toggleLoading(): void {
    this.loading.update((loading) => !loading);
  }

  protected failAgain(): void {
    this.asked = 0;
  }

  // --- layout ---
  protected readonly layout = {
    name: control(''),
    code: control(''),
    country: control('United Arab Emirates'),
    active: control(true),
    address: control(''),
  };

  // --- form modal ---
  /** What the last demonstration said happened. */
  protected readonly modalResult = signal('Nothing opened yet.');

  protected openCompany(
    name: string,
    config: { readonly title: string; readonly description?: string; readonly mode?: 'create' | 'edit' | 'view'; readonly saveAndNew?: boolean; readonly recordLabel?: string; readonly size?: 'md' | 'lg' },
    data: Omit<DemoFormData, 'report'>,
  ): void {
    const ref = this.modals.open<KitCompanyForm, CompanyValue, DemoFormData>(KitCompanyForm, {
      mode: 'create',
      ...config,
      data: { ...data, report: (what) => this.modalResult.set(`${name}: ${what}.`) },
    });
    ref.closed.subscribe((result) => {
      if (config.mode === 'view' && result) {
        // Edit was pressed: the same record, in the same modal, for editing.
        this.openCompany(name, { title: 'Edit company', mode: 'edit' }, { ...data, initial: result, canEdit: false });
        return;
      }
      this.modalResult.set(`${name}: ${result ? `closed with "${result.name}"` : 'dismissed, nothing saved'}.`);
    });
  }

  protected readonly modalDemos: readonly { readonly name: string; readonly note: string; readonly open: () => void }[] = [
    {
      name: 'Add company',
      note: 'Saves in a moment: the toast, and the modal closes with the record.',
      open: () => this.openCompany('Add company', { title: 'Add company', description: 'A company owns branches, users and documents.' }, { outcome: 'works' }),
    },
    {
      name: 'The server refuses',
      note: 'The first Save is refused: the code goes beside its field, the rest in the alert, focus on the field. Change the code and save again.',
      open: () => this.openCompany('The server refuses', { title: 'Add company' }, { outcome: 'refuses-first' }),
    },
    {
      name: 'The server is away',
      note: 'A message only: an alert above the fields, and nothing is lost.',
      open: () => this.openCompany('The server is away', { title: 'Add company', size: 'md' }, { outcome: 'fails' }),
    },
    {
      name: 'Save and New',
      note: 'Create mode: saves, starts over, and keeps the country.',
      open: () => this.openCompany('Save and New', { title: 'Add company', saveAndNew: true }, { outcome: 'works', keep: ['country'], initial: { country: 'IN' } }),
    },
    {
      name: 'Another verb',
      note: 'The one filled button says what it does ("Read files"), not "Save": everything else is the same, from the check of the fields to the answer of the server.',
      open: () => this.openCompany('Another verb', { title: 'Import company from a file' }, { outcome: 'works', compact: true, saveLabel: 'Read files' }),
    },
    {
      name: 'A small one',
      note: 'Two fields: a small modal, one column.',
      open: () => this.openCompany('A small one', { title: 'Add company type' }, { outcome: 'works', compact: true }),
    },
    {
      name: 'Edit company',
      note: 'The same form, filled with the record: it is not changed until someone changes it.',
      open: () =>
        this.openCompany(
          'Edit company',
          { title: 'Edit company', mode: 'edit', recordLabel: 'NWT' },
          { outcome: 'works', initial: { name: 'Northwind Trading', code: 'NWT', country: 'AE', currency: 'AED', status: 'hold', address: 'Dubai Marina\nUnit 4' } },
        ),
    },
    {
      name: 'Completed while it is open',
      note: 'Complete leaves nothing to save: Close takes the place of Cancel and Save, and the keyboard goes there. Change again puts it back, with the keyboard in the first field.',
      open: () =>
        this.openCompany(
          'Completed while it is open',
          { title: 'Edit company type', mode: 'edit', recordLabel: 'NWT' },
          { outcome: 'works', compact: true, completes: true, initial: { name: 'Northwind Trading', code: 'NWT' } },
        ),
    },
    {
      name: 'View company',
      note: 'Read-only, with Edit and Close. Edit opens the same record for editing.',
      open: () =>
        this.openCompany(
          'View company',
          { title: 'Northwind Trading', mode: 'view', recordLabel: 'NWT' },
          { outcome: 'works', canEdit: true, initial: { name: 'Northwind Trading', code: 'NWT', country: 'AE', currency: 'AED', status: 'active', active: true, address: 'Dubai Marina\nUnit 4', notes: '' } },
        ),
    },
  ];
}
