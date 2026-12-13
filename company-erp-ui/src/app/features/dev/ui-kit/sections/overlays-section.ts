import { Component, computed, inject, signal } from '@angular/core';
import { FormControl, ReactiveFormsModule, Validators } from '@angular/forms';
import { map, timer, type Observable } from 'rxjs';
import {
  Alert,
  Button,
  CancelButton,
  Card,
  ConfirmService,
  DeleteButton,
  DrawerFooter,
  DrawerService,
  ExportMenu,
  FILE_EXPORTER,
  FormActions,
  Icon,
  IconButton,
  InboxBell,
  Lookup,
  MenuButton,
  ModalFooter,
  ModalService,
  MultiSelect,
  NotificationService,
  PERMISSION_CHECKER,
  Popover,
  SaveButton,
  Select,
  TextInput,
  ToastHost,
  Tooltip,
  injectDrawer,
  injectModal,
  type DrawerConfig,
  type ExportParams,
  type FileExporter,
  type InboxItem,
  type LookupOption,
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

/** What a sheet of the "drawer" demonstrations is asked to hold. */
interface SheetData {
  /** How many lines of text it has under its form, so that it can be made to scroll. */
  readonly lines: number;
  readonly form: boolean;
  readonly footer: boolean;
  /** A button that asks a question, which is a modal over the drawer. */
  readonly question?: boolean;
}

const STATUSES: readonly SelectOption<string>[] = [
  { value: 'open', label: 'Open' },
  { value: 'closed', label: 'Closed' },
  { value: 'locked', label: 'Locked' },
];

const WHO: readonly LookupOption<number>[] = [
  { value: 1, label: 'Ada Lovelace', description: 'Finance' },
  { value: 2, label: 'Grace Hopper', description: 'Purchasing' },
  { value: 3, label: 'Alan Turing', description: 'Operations' },
];

/**
 * What a drawer of the demonstrations holds: filters, as the one on a phone would, and a footer. A list of the multi-select and the lookup
 * open above it, to show that they are not clipped by it; and a question can be asked from it, which is a modal over the drawer.
 */
@Component({
  selector: 'erp-kit-drawer-sheet',
  imports: [ReactiveFormsModule, Button, CancelButton, DrawerFooter, FormActions, Lookup, MultiSelect, TextInput],
  template: `
    @if (data.form) {
      <div class="form">
        <erp-text-input label="Text" hint="Part of a name or a code." [formControl]="text" />
        <erp-multi-select label="Statuses" [options]="statuses" [formControl]="chosen" />
        <erp-lookup label="Assigned to" [search]="find" [formControl]="who" />
      </div>
    }
    @if (data.question) {
      <erp-button icon="circle-help" (action)="ask()">Reset everything…</erp-button>
    }
    @for (line of lines; track line) {
      <p class="line">Line {{ line }} of what the sheet has to say.</p>
    }
    @if (data.footer) {
      <ng-template erpDrawerFooter>
        <erp-form-actions>
          <erp-cancel-button (action)="drawer.close()" />
          <erp-button variant="primary" (action)="drawer.close('applied')">Apply</erp-button>
        </erp-form-actions>
      </ng-template>
    }
  `,
  styles: `
    .form {
      display: grid;
      gap: var(--erp-space-2);
      margin-block-end: var(--erp-space-3);
    }

    .line {
      margin: 0 0 var(--erp-space-2);
      color: var(--erp-color-text-muted);
      font-size: var(--erp-font-size-sm);
    }
  `,
})
export class KitDrawerSheet {
  protected readonly drawer = injectDrawer<SheetData, string>();
  private readonly confirm = inject(ConfirmService);

  protected readonly data = this.drawer.data;
  protected readonly lines = Array.from({ length: this.data.lines }, (_, index) => index + 1);
  protected readonly statuses = STATUSES;
  protected readonly text = new FormControl('');
  protected readonly chosen = new FormControl<readonly string[]>(['open']);
  protected readonly who = new FormControl<number | null>(null);
  protected readonly find = (term: string): Observable<readonly LookupOption<number>[]> =>
    timer(300).pipe(map(() => WHO.filter((option) => option.label.toLowerCase().includes(term.trim().toLowerCase()))));

  protected async ask(): Promise<void> {
    const yes = await this.confirm.ask({ title: 'Reset everything?', message: 'The filters go back to what they were when the list opened.', confirmLabel: 'Reset', cancelLabel: 'Keep them', tone: 'danger' });
    if (yes) {
      this.drawer.close('reset');
    }
  }
}

/** A modal that tries to open a drawer, which is refused, with the reason shown. */
@Component({
  selector: 'erp-kit-drawer-in-modal',
  imports: [Alert, Button, CancelButton, FormActions, ModalFooter],
  template: `
    <p class="text">A drawer is a layer over the page. A modal is one already, so a drawer over it would be a layer over a layer.</p>
    <erp-button icon="panel-right" (action)="tryIt()">Open a drawer from here</erp-button>
    @if (refused()) {
      <erp-alert class="alert" tone="warning" heading="Refused">{{ refused() }}</erp-alert>
    }
    <ng-template erpModalFooter>
      <erp-form-actions><erp-cancel-button (action)="modal.requestClose()">Close</erp-cancel-button></erp-form-actions>
    </ng-template>
  `,
  styles: `
    .text {
      margin: 0 0 var(--erp-space-3);
      color: var(--erp-color-text-muted);
    }

    .alert {
      display: block;
      margin-block-start: var(--erp-space-3);
    }
  `,
})
export class KitDrawerInModal {
  protected readonly modal = injectModal();
  private readonly drawers = inject(DrawerService);
  protected readonly refused = signal('');

  protected tryIt(): void {
    try {
      this.drawers.open(KitDrawerSheet, { title: 'Filters', data: { lines: 1, form: false, footer: false } satisfies SheetData });
    } catch (error) {
      this.refused.set(error instanceof Error ? error.message : String(error));
    }
  }
}

const minutesAgo = (minutes: number): string => new Date(Date.now() - minutes * 60_000).toISOString();

/** What the bell of the demonstrations lists: three things the person was told, two of them not yet read. */
const TOLD: readonly InboxItem[] = [
  { id: 1, title: 'RFQ 2026-0012 is waiting for your approval', body: 'Submitted by Ada Lovelace.', createdAt: minutesAgo(5), isRead: false },
  { id: 2, title: 'RFQ 2026-0011 was approved', body: 'It is ready to be sent to the suppliers.', createdAt: minutesAgo(3 * 60), isRead: false },
  { id: 3, title: 'RFQ 2026-0009 was returned', body: 'The quantity of line 4 needs another look, and the delivery date of line 6 is before the order date.', createdAt: minutesAgo(30 * 60), isRead: true },
];

/** The rights the demonstrations of the print and export menu hold: the others (`demo.nothing`, `demo.restricted`) are not held. */
const DEMO_RIGHTS: ReadonlySet<string> = new Set(['demo.print', 'demo.export']);

const queryOf = (params: ExportParams | undefined): string =>
  Object.entries(params ?? {})
    .filter(([, value]) => value !== null && value !== undefined && value !== '')
    .map(([name, value]) => `${name}=${String(value)}`)
    .join('&');

/**
 * What the print and export menu is given in the UI kit in place of the application's own: it asks the server for nothing. It says what it was asked for, takes a
 * moment (so that the menu can be seen working), and answers as the address of the demonstration says: a list that is too long is refused, and a browser that blocks
 * a tab saves the PDF instead.
 */
class KitExporter implements FileExporter {
  readonly said = signal('Nothing asked yet.');

  async download(url: string, fallbackName: string, params?: ExportParams): Promise<string> {
    this.said.set(`Download: ${url}?${queryOf(params)}, saved as ${fallbackName} unless the server names it.`);
    await wait();
    return this.refuse(url) ?? fallbackName;
  }

  async openInNewTab(url: string, fallbackName: string, params?: ExportParams): Promise<'opened' | 'saved'> {
    this.said.set(`Print: ${url}?${queryOf(params)}, shown in a new tab.`);
    await wait();
    this.refuse(url);
    return url.startsWith('/demo/blocked') ? 'saved' : 'opened';
  }

  private refuse(url: string): undefined {
    if (url.startsWith('/demo/too-long')) {
      throw new Error('The list has 12,000 rows, and at most 5,000 can be put in a file. Narrow it by search or by the filters.');
    }
    return undefined;
  }
}

const wait = (): Promise<void> => new Promise((resolve) => setTimeout(resolve, 600));

/** One of the drawer demonstrations: a button, and what it opens. */
interface DrawerDemo {
  readonly name: string;
  readonly note: string;
  readonly open: () => void;
}

/**
 * The UI kit's "overlays" cards: every component of the shared library's overlays group in every variant and state. Owned by that group;
 * the page (ui-kit.html) only places it.
 */
@Component({
  selector: 'erp-kit-overlays',
  imports: [Button, Card, DeleteButton, ExportMenu, Icon, IconButton, InboxBell, MenuButton, Popover, ReactiveFormsModule, Select, ToastHost, Tooltip],
  // The print and export menu is shown with a checker that holds two rights and an exporter that asks the server for nothing.
  providers: [KitExporter, { provide: FILE_EXPORTER, useExisting: KitExporter }, { provide: PERMISSION_CHECKER, useValue: { can: (code: string) => DEMO_RIGHTS.has(code) } }],
  templateUrl: './overlays-section.html',
  styleUrl: './overlays-section.scss',
})
export class KitOverlaysSection {
  private readonly modals = inject(ModalService);
  private readonly drawers = inject(DrawerService);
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

  // --- the print and export menu ---------------------------------------------------------------------------------------------
  protected readonly exported = inject(KitExporter);
  /** What a list shows: its page and its paging, which a file leaves out, and its search, filters and sort, which it keeps. */
  protected readonly demoQuery = (): ExportParams => ({ page: 2, pageSize: 25, sortBy: 'code', sortDirection: 'asc', search: 'bolt', status: 'active' });

  // --- the inbox bell --------------------------------------------------------------------------------------------------------
  protected readonly told = signal<readonly InboxItem[]>(TOLD);
  protected readonly unread = computed(() => this.told().filter((item) => !item.isRead).length);
  protected readonly bellResult = signal('Nothing done yet.');
  protected readonly lines = TOLD.slice(0, 2);
  protected readonly nothing: readonly InboxItem[] = [];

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

  protected bellOpened(): void {
    this.bellResult.set('The panel was opened: this is where the screen asks for the list.');
  }

  protected bellSelected(item: InboxItem): void {
    this.told.update((items) => items.map((candidate) => (candidate.id === item.id ? { ...candidate, isRead: true } : candidate)));
    this.bellResult.set(`You chose "${item.title}": it is read now, and the screen would take you to where it leads.`);
  }

  protected bellMarkedAll(): void {
    this.told.update((items) => items.map((item) => ({ ...item, isRead: true })));
    this.bellResult.set('All were marked as read.');
  }

  protected bellReset(): void {
    this.told.set(TOLD);
    this.bellResult.set('Nothing done yet.');
  }

  protected bellRetried(): void {
    this.bellResult.set('Asked again after the failure.');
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

  // --- drawers -----------------------------------------------------------------------------------------------------------------
  protected readonly drawerResult = signal('Nothing opened yet.');
  protected readonly drawerDemos: readonly DrawerDemo[] = [
    {
      name: 'From the end',
      note: 'The default: medium, with a form and a footer. Open the lists in it: they are not clipped. Escape, the close button and a press on the dimmed page close it.',
      open: () => this.openDrawer('From the end', { title: 'Filters', description: 'Narrow the list down.' }, { lines: 3, form: true, footer: true }),
    },
    {
      name: 'From the start',
      note: 'Small, from the start edge.',
      open: () => this.openDrawer('From the start', { title: 'Menu', side: 'start', size: 'sm' }, { lines: 6, form: false, footer: false }),
    },
    {
      name: 'From the bottom',
      note: 'A sheet from the bottom; on a phone it is a full-height sheet.',
      open: () => this.openDrawer('From the bottom', { title: 'Filters', side: 'bottom', size: 'md' }, { lines: 3, form: true, footer: true }),
    },
    {
      name: 'Large',
      note: 'The widest sheet that is not the whole window.',
      open: () => this.openDrawer('Large', { title: 'Working context', description: 'Company, branch and financial period.', size: 'lg' }, { lines: 4, form: true, footer: true }),
    },
    {
      name: 'Full width',
      note: 'The whole window.',
      open: () => this.openDrawer('Full width', { title: 'Everything', size: 'full' }, { lines: 8, form: true, footer: true }),
    },
    {
      name: 'A long body',
      note: 'The body scrolls and is flat; the header and the footer stay in view, with a soft shadow where there is more to see.',
      open: () => this.openDrawer('A long body', { title: 'Terms', description: 'Read to the end.' }, { lines: 40, form: false, footer: true }),
    },
    {
      name: 'Ask a question',
      note: 'A question asked from a drawer is a modal over it. Answer no, and the drawer is still there.',
      open: () => this.openDrawer('Ask a question', { title: 'Filters' }, { lines: 2, form: true, footer: true, question: true }),
    },
  ];

  protected openDrawer(name: string, config: Omit<DrawerConfig, 'data'>, data: SheetData): void {
    const ref = this.drawers.open<KitDrawerSheet, string, SheetData>(KitDrawerSheet, { ...config, data });
    ref.closed.subscribe((result) => this.drawerResult.set(`${name}: ${result ? `closed with "${result}"` : 'dismissed, nothing applied'}.`));
  }

  protected openModalWithDrawer(): void {
    this.modals.open(KitDrawerInModal, { title: 'A modal', description: 'Try to open a drawer over it.', mode: 'create', size: 'sm' });
  }

  // --- a select inside a modal -----------------------------------------------------------------------------------------------
  protected openModal(): void {
    this.modals.open(KitSelectModal, { title: 'A select inside a modal', description: 'Open a list, press Escape: the list closes, this window stays.', mode: 'create' });
  }
}
