import { Component, inject, signal } from '@angular/core';
import { FormControl, ReactiveFormsModule, Validators } from '@angular/forms';
import {
  Button,
  CancelButton,
  Card,
  DeleteButton,
  FormActions,
  Icon,
  IconButton,
  MenuButton,
  ModalFooter,
  ModalService,
  NotificationService,
  Popover,
  SaveButton,
  Select,
  ToastHost,
  Tooltip,
  injectModal,
  type MenuItem,
  type SelectOption,
} from '@erp/ui';

interface Company {
  readonly id: number;
  readonly name: string;
}

const COUNTRIES = [
  ['AE', 'United Arab Emirates', 'AED'],
  ['IN', 'India', 'INR'],
  ['SA', 'Saudi Arabia', 'SAR'],
  ['GB', 'United Kingdom', 'GBP'],
  ['SG', 'Singapore', 'SGD'],
  ['US', 'United States', 'USD'],
  ['DE', 'Germany', 'EUR'],
  ['FR', 'France', 'EUR'],
  ['ES', 'Spain', 'EUR'],
  ['IT', 'Italy', 'EUR'],
  ['NL', 'Netherlands', 'EUR'],
  ['CH', 'Switzerland', 'CHF'],
  ['SE', 'Sweden', 'SEK'],
  ['NO', 'Norway', 'NOK'],
  ['JP', 'Japan', 'JPY'],
  ['CN', 'China', 'CNY'],
  ['KR', 'South Korea', 'KRW'],
  ['AU', 'Australia', 'AUD'],
  ['NZ', 'New Zealand', 'NZD'],
  ['CA', 'Canada', 'CAD'],
  ['MX', 'Mexico', 'MXN'],
  ['BR', 'Brazil', 'BRL'],
  ['AR', 'Argentina', 'ARS'],
  ['ZA', 'South Africa', 'ZAR'],
  ['EG', 'Egypt', 'EGP'],
  ['KE', 'Kenya', 'KES'],
  ['NG', 'Nigeria', 'NGN'],
  ['TR', 'Turkey', 'TRY'],
  ['QA', 'Qatar', 'QAR'],
  ['KW', 'Kuwait', 'KWD'],
  ['BH', 'Bahrain', 'BHD'],
  ['OM', 'Oman', 'OMR'],
  ['JO', 'Jordan', 'JOD'],
  ['LB', 'Lebanon', 'LBP'],
  ['PK', 'Pakistan', 'PKR'],
  ['BD', 'Bangladesh', 'BDT'],
  ['LK', 'Sri Lanka', 'LKR'],
  ['TH', 'Thailand', 'THB'],
  ['MY', 'Malaysia', 'MYR'],
  ['ID', 'Indonesia', 'IDR'],
  ['VN', 'Vietnam', 'VND'],
  ['PH', 'Philippines', 'PHP'],
  ['CI', 'Côte d’Ivoire', 'XOF'],
  ['AT', 'Österreich (Austria)', 'EUR'],
] as const;

const COMPANIES: readonly Company[] = [
  { id: 1, name: 'Northwind Trading' },
  { id: 2, name: 'Gulf Horizon Logistics' },
  { id: 3, name: 'Acme Industrial Supplies' },
];

/**
 * What the small modal of the "inside a modal" demonstration holds: a select and a searchable one, so that the stacking can be seen
 * (the list opens above the modal), Escape closed (it closes the list and leaves the modal), and focus followed (it returns to the
 * control). A menu and a tooltip are in it too.
 */
@Component({
  selector: 'erp-kit-select-modal',
  imports: [ReactiveFormsModule, Button, CancelButton, FormActions, IconButton, MenuButton, ModalFooter, SaveButton, Select, Tooltip],
  template: `
    <div class="form">
      <erp-select label="Role" hint="What the user may do" [options]="roles" [formControl]="role" />
      <erp-select label="Country" [searchable]="true" [options]="countries" [formControl]="country" />
      <div class="actions">
        <erp-menu-button label="Row actions" [items]="items" (itemSelected)="chosen = $event" />
        <erp-icon-button icon="circle-help" label="Help" erpTooltip="Escape closes a list; a second Escape closes this window." />
        <span class="chosen">Last menu choice: {{ chosen || 'none' }}</span>
      </div>
      <div class="actions">
        <erp-button size="sm" icon="bell" (action)="toast()">Show a toast</erp-button>
        <span class="chosen">A toast appears above the modal, which Save and New relies on.</span>
      </div>
    </div>
    <ng-template erpModalFooter>
      <erp-form-actions>
        <erp-cancel-button (action)="modal.requestClose()" />
        <erp-save-button (action)="modal.close('saved')" />
      </erp-form-actions>
    </ng-template>
  `,
  styles: `
    .form {
      display: grid;
      gap: var(--erp-space-2);
    }

    .actions {
      display: flex;
      align-items: center;
      gap: var(--erp-space-3);
    }

    .chosen {
      color: var(--erp-color-text-muted);
      font-size: var(--erp-font-size-sm);
    }
  `,
})
export class KitSelectModal {
  protected readonly modal = injectModal<unknown, string>();
  private readonly notifications = inject(NotificationService);

  protected readonly roles: readonly SelectOption<string>[] = [
    { value: 'admin', label: 'Administrator', description: 'Everything, in every module', icon: 'shield-check' },
    { value: 'buyer', label: 'Purchasing officer', description: 'Raises and approves purchase orders', icon: 'building' },
    { value: 'viewer', label: 'Viewer', description: 'Reads, never changes', icon: 'eye' },
  ];
  protected readonly countries: readonly SelectOption<string>[] = COUNTRIES.map(([value, label]) => ({ value, label }));
  protected readonly items: readonly MenuItem[] = [
    { id: 'edit', label: 'Edit', icon: 'pencil' },
    { id: 'delete', label: 'Delete', icon: 'trash-2', tone: 'danger', separatorBefore: true },
  ];

  protected readonly role = new FormControl<string | null>('viewer');
  protected readonly country = new FormControl<string | null>(null);
  protected chosen = '';

  protected toast(): void {
    this.notifications.success('Company added.', { title: 'Saved', action: { label: 'Undo', run: () => undefined } });
  }

  constructor() {
    this.role.valueChanges.subscribe(() => this.modal.setDirty());
    this.country.valueChanges.subscribe(() => this.modal.setDirty());
  }
}

/**
 * The UI kit's "overlays" cards: every component of the shared library's overlays group in every variant and state. Owned by that group;
 * the page (ui-kit.html) only places it.
 */
@Component({
  selector: 'erp-kit-overlays',
  imports: [Button, Card, DeleteButton, Icon, IconButton, MenuButton, Popover, ReactiveFormsModule, Select, ToastHost, Tooltip],
  templateUrl: './overlays-section.html',
  styleUrl: './overlays-section.scss',
})
export class KitOverlaysSection {
  private readonly modals = inject(ModalService);
  private readonly notifications = inject(NotificationService);

  // --- the options ---------------------------------------------------------------------------------------------------------
  protected readonly countries: readonly SelectOption<string>[] = COUNTRIES.map(([value, label]) => ({ value, label }));
  protected readonly countriesWithCurrency: readonly SelectOption<string>[] = COUNTRIES.map(([value, label, currency]) => ({ value, label, description: currency }));
  protected readonly roles: readonly SelectOption<string>[] = [
    { value: 'admin', label: 'Administrator', description: 'Everything, in every module', icon: 'shield-check' },
    { value: 'buyer', label: 'Purchasing officer', description: 'Raises and approves purchase orders', icon: 'building' },
    { value: 'accountant', label: 'Accountant', description: 'Posts and reconciles; cannot approve payments', icon: 'calendar-days' },
    { value: 'viewer', label: 'Viewer', description: 'Reads, never changes', icon: 'eye' },
    { value: 'auditor', label: 'Auditor', description: 'Not available in this plan', icon: 'lock', disabled: true },
  ];
  protected readonly longList: readonly SelectOption<number>[] = Array.from({ length: 300 }, (_, index) => ({
    value: index + 1,
    label: `Supplier ${String(index + 1).padStart(3, '0')}`,
    description: index % 3 === 0 ? 'Dubai' : index % 3 === 1 ? 'Riyadh' : 'Mumbai',
  }));
  protected readonly longText: readonly SelectOption<string>[] = [
    { value: 'one', label: 'Gulf Horizon Logistics and Trading International Limited (Branch office for the Northern Emirates and the Sultanate of Oman)' },
    { value: 'two', label: 'Short' },
  ];
  protected readonly companyOptions: readonly SelectOption<Company>[] = COMPANIES.map((company) => ({ value: company, label: company.name }));
  protected readonly sameCompany = (a: Company, b: Company): boolean => a.id === b.id;

  protected readonly companies: readonly SelectOption<number>[] = [
    { value: 1, label: 'Northwind Trading', description: 'Dubai · AED' },
    { value: 2, label: 'Gulf Horizon Logistics', description: 'Riyadh · SAR' },
    { value: 3, label: 'Acme Industrial Supplies', description: 'Mumbai · INR' },
  ];
  protected readonly branches: readonly SelectOption<number>[] = [
    { value: 11, label: 'Head Office' },
    { value: 12, label: 'Dubai Marina' },
    { value: 13, label: 'Abu Dhabi' },
    { value: 14, label: 'Sharjah (closed)', disabled: true },
  ];
  protected readonly years: readonly SelectOption<number>[] = [
    { value: 2026, label: 'FY 2026', description: 'Jan 2026 to Dec 2026' },
    { value: 2025, label: 'FY 2025', description: 'Jan 2025 to Dec 2025' },
  ];
  protected readonly periods: readonly SelectOption<number>[] = [
    { value: 1226, label: 'Dec 2026', description: 'Open' },
    { value: 1126, label: 'Nov 2026', description: 'Closed' },
    { value: 1026, label: 'Oct 2026', description: 'Locked' },
  ];
  protected readonly longChip: readonly SelectOption<string>[] = [{ value: 'long', label: 'Gulf Horizon Logistics and Trading International Limited' }];

  protected readonly rowMenu: readonly MenuItem[] = [
    { id: 'view', label: 'View', icon: 'eye' },
    { id: 'edit', label: 'Edit', icon: 'pencil' },
    { id: 'duplicate', label: 'Duplicate', icon: 'copy-plus' },
    { id: 'archive', label: 'Archive (not allowed now)', icon: 'inbox', disabled: true },
    { id: 'delete', label: 'Delete', icon: 'trash-2', tone: 'danger', separatorBefore: true },
  ];
  protected readonly accountMenu: readonly MenuItem[] = [
    { id: 'profile', label: 'Your profile', icon: 'user' },
    { id: 'password', label: 'Change password', icon: 'key-round' },
    { id: 'appearance', label: 'Appearance', icon: 'palette' },
    { id: 'logout', label: 'Log out', icon: 'log-out', separatorBefore: true },
  ];
  protected readonly shortMenu: readonly MenuItem[] = [
    { id: 'export', label: 'Export' },
    { id: 'print', label: 'Print' },
    { id: 'import', label: 'Import' },
  ];

  // --- the form controls -----------------------------------------------------------------------------------------------------
  protected readonly basic = new FormControl<string | null>(null);
  protected readonly required = new FormControl<string | null>(null, Validators.required);
  protected readonly server = new FormControl<string | null>('AE');
  protected readonly searchable = new FormControl<string | null>('IN');
  protected readonly withDescriptions = new FormControl<string | null>('admin');
  protected readonly long = new FormControl<number | null>(null);
  protected readonly clearable = new FormControl<string | null>('SA');
  protected readonly disabled = new FormControl<string | null>({ value: 'AE', disabled: true });
  protected readonly readonlyValue = new FormControl<string | null>('GB');
  protected readonly unknown = new FormControl<string | null>('ZZ');
  protected readonly objects = new FormControl<Company | null>({ id: 2, name: 'Gulf Horizon Logistics' });
  protected readonly small = new FormControl<string | null>('AE');
  protected readonly medium = new FormControl<string | null>('AE');
  protected readonly large = new FormControl<string | null>('AE');
  protected readonly longTextValue = new FormControl<string | null>('one');

  protected readonly loading = signal(true);

  // Chips, held in signals: no form is needed for a control that only reports a choice.
  protected readonly company = signal<number | null>(1);
  protected readonly branch = signal<number | null>(11);
  protected readonly year = signal<number | null>(2026);
  protected readonly period = signal<number | null>(1226);
  protected readonly clearableChip = signal<number | null>(1);
  protected readonly chipLong = signal<string | null>('long');
  protected readonly onlyCompany = signal<number | null>(1);

  protected readonly lastChoice = signal('Nothing chosen yet.');
  protected readonly popoverResult = signal('');

  protected touchRequired(): void {
    this.required.markAsTouched();
  }

  protected rejectOnTheServer(): void {
    this.server.setErrors({ server: 'This code is already used by another company.' });
    this.server.markAsTouched();
  }

  protected clearServer(): void {
    this.server.setErrors(null);
  }

  protected toggleLoading(): void {
    this.loading.update((loading) => !loading);
  }

  protected chose(menu: string, id: string): void {
    this.lastChoice.set(`${menu}: you chose "${id}".`);
  }

  // --- toasts ----------------------------------------------------------------------------------------------------------------
  protected info(): void {
    this.notifications.info('Your changes are saved automatically.');
  }

  protected success(): void {
    this.notifications.success('Company added.', { title: 'Saved' });
  }

  protected warning(): void {
    this.notifications.warning('This financial period closes in two days.', { title: 'Heads up' });
  }

  protected error(): void {
    this.notifications.error('The company could not be saved. Try again in a moment.', { title: 'Not saved' });
  }

  protected withAction(): void {
    this.notifications.success('Company deleted.', {
      action: { label: 'Undo', run: () => this.notifications.info('The company is back.') },
    });
  }

  protected stays(): void {
    this.notifications.info('This one stays until you dismiss it.', { title: 'No timer', duration: null });
  }

  protected dismissAll(): void {
    this.notifications.dismissAll();
  }

  // --- a select inside a modal -----------------------------------------------------------------------------------------------
  protected openModal(): void {
    this.modals.open(KitSelectModal, { title: 'A select inside a modal', description: 'Open a list, press Escape: the list closes, this window stays.', mode: 'create' });
  }
}
