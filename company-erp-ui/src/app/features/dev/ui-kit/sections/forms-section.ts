import { Component, afterNextRender, inject, signal } from '@angular/core';
import { FormControl, ReactiveFormsModule, Validators } from '@angular/forms';
import {
  Button,
  Card,
  Checkbox,
  FormGrid,
  FormSection,
  FormSpan,
  ModalService,
  PasswordInput,
  RadioGroup,
  SegmentedControl,
  TextInput,
  Textarea,
  type ControlSize,
  type IconName,
  type RadioOption,
  type SegmentedOption,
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

/**
 * The UI kit's "forms" cards: every component of the shared library's forms group in every variant and state. Owned by that group;
 * the page (ui-kit.html) only places it.
 *
 * Hover and the focus ring cannot be shown on a still page: press Tab to see the ring, and point at a field to see its hover. The
 * "Invalid" fields are real controls that were touched with an error, so what they show is what a form shows after a failed Save.
 */
@Component({
  selector: 'erp-kit-forms',
  imports: [ReactiveFormsModule, Button, Card, Checkbox, FormGrid, FormSection, FormSpan, PasswordInput, RadioGroup, SegmentedControl, TextInput, Textarea],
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
