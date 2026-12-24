import { Component, computed, effect, forwardRef, signal } from '@angular/core';
import {
  AddButton,
  Button,
  Card,
  DataCell,
  DataColumn,
  DataFooterCell,
  DataTable,
  DescriptionItem,
  DescriptionList,
  Disclosure,
  ExportButton,
  FilterBar,
  ListPage,
  PERMISSION_CHECKER,
  Paginator,
  Radio,
  RowActions,
  SegmentedControl,
  Select,
  StatusBadge,
  injectListQuery,
  type ListParams,
  type PermissionChecker,
  type RowAction,
  type RowTone,
  type SegmentedOption,
  type SelectOption,
  type SortState,
  type StatusTone,
} from '@erp/ui';

interface Company {
  readonly id: number;
  readonly code: string;
  readonly name: string;
  readonly country: string;
  readonly branches: number;
  readonly active: boolean;
  readonly deleted: boolean;
}

const company = (id: number, code: string, name: string, country: string, branches: number, state: 'active' | 'inactive' | 'deleted' = 'active'): Company => ({
  id,
  code,
  name,
  country,
  branches,
  active: state === 'active',
  deleted: state === 'deleted',
});

/** What the demonstrations list: made-up companies, enough of them for a few pages. */
const COMPANIES: readonly Company[] = [
  company(1, 'ACME', 'Acme Trading', 'United Arab Emirates', 4),
  company(2, 'BCN', 'Beacon Logistics', 'India', 12),
  company(3, 'CBL', 'Cobalt Foods', 'Saudi Arabia', 3),
  company(4, 'DLT', 'Delta Engineering', 'Egypt', 0, 'deleted'),
  company(5, 'EVG', 'Evergreen Textiles', 'India', 7),
  company(6, 'FLC', 'Falcon Petrochemicals', 'Oman', 2),
  company(7, 'GRN', 'Granite Construction', 'Qatar', 5, 'inactive'),
  company(8, 'HRB', 'Harbor Shipping', 'United Arab Emirates', 9),
  company(9, 'IND', 'Indigo Software', 'India', 1),
  company(10, 'JNP', 'Juniper Health', 'Kuwait', 6),
  company(11, 'KEY', 'Keystone Metals', 'Bahrain', 2),
  company(12, 'LOT', 'Lotus Hospitality', 'Egypt', 14),
  company(13, 'MRD', 'Meridian Retail', 'Saudi Arabia', 21),
  company(14, 'NWT', 'Northwind Traders', 'United Arab Emirates', 8),
  company(15, 'ORC', 'Orchid Pharma', 'India', 3, 'inactive'),
  company(16, 'PIN', 'Pinnacle Motors', 'Oman', 5),
  company(17, 'QTZ', 'Quartz Mining', 'Egypt', 0, 'deleted'),
  company(18, 'RVS', 'Riverside Dairy', 'Qatar', 4),
  company(19, 'SMT', 'Summit Capital', 'Bahrain', 1),
  company(20, 'TTN', 'Titan Steel', 'Saudi Arabia', 11),
  company(21, 'UNI', 'Union Packaging', 'Kuwait', 3),
  company(22, 'VTX', 'Vertex Energy', 'Oman', 6, 'inactive'),
  company(23, 'WLW', 'Willow Paper', 'India', 2),
  company(24, 'ZEN', 'Zenith Aviation', 'United Arab Emirates', 17),
];

/** How long the demonstration "server" takes to answer, and how long when it is asked to be slow. */
export const DEMO_DELAY_MS = 350;
export const DEMO_SLOW_MS = 4000;

interface Answer {
  readonly items: readonly Company[];
  readonly total: number;
  readonly pageCount: number;
}

const NOTHING: Answer = { items: [], total: 0, pageCount: 1 };

/** What an API does with a list's parameters (`page`, `pageSize`, `sortBy`, `sortDirection`, `search`, `status`), in the browser. */
function answer(params: ListParams): Answer {
  const search = String(params['search'] ?? '').toLowerCase();
  const status = String(params['status'] ?? 'all');
  const by = String(params['sortBy'] ?? 'name');
  const direction = params['sortDirection'] === 'desc' ? -1 : 1;

  const matching = COMPANIES.filter((found) => {
    const inStatus =
      status === 'deleted' ? found.deleted : !found.deleted && (status === 'all' || (status === 'active' ? found.active : !found.active));
    return inStatus && (search === '' || found.code.toLowerCase().includes(search) || found.name.toLowerCase().includes(search));
  });
  const sorted = sortCompanies(matching, { by, direction: direction === 1 ? 'asc' : 'desc' });

  const size = Number(params['pageSize']) || 10;
  const page = Number(params['page']) || 1;
  return { items: sorted.slice((page - 1) * size, page * size), total: sorted.length, pageCount: Math.max(1, Math.ceil(sorted.length / size)) };
}

function sortCompanies(rows: readonly Company[], sort: SortState | null): readonly Company[] {
  if (sort === null) {
    return rows;
  }

  const sign = sort.direction === 'asc' ? 1 : -1;
  return [...rows].sort((a, b) => {
    const left = a[sort.by as keyof Company];
    const right = b[sort.by as keyof Company];
    const order = typeof left === 'number' && typeof right === 'number' ? left - right : String(left).localeCompare(String(right));
    return order * sign || a.id - b.id;
  });
}

const statusOf = (row: Company): { readonly tone: StatusTone; readonly label: string } =>
  row.deleted ? { tone: 'danger', label: 'Deleted' } : row.active ? { tone: 'success', label: 'Active' } : { tone: 'neutral', label: 'Inactive' };

/** What a row of the table with many columns is: an item, and what each bidder asks for it. */
interface Offer {
  readonly id: number;
  readonly name: string;
  readonly specification: string;
  readonly prices: Readonly<Record<string, string>>;
}

const BIDDERS: readonly { readonly code: string; readonly name: string }[] = [
  { code: 'BID-1', name: 'Northern Valve and Fitting Company' },
  { code: 'BID-2', name: 'Harbor Supplies' },
  { code: 'BID-3', name: 'Crescent Trading' },
  { code: 'BID-4', name: 'Falcon Industrial' },
  { code: 'BID-5', name: 'Orchid Engineering' },
];

const OFFERS: readonly Offer[] = [
  { id: 1, name: 'Spiral wound gasket', specification: 'Four inches, class 300, stainless steel with graphite.', prices: { 'BID-1': '13.00', 'BID-2': '14.20', 'BID-3': '13.90', 'BID-4': '15.10' } },
  { id: 2, name: 'Ball valve, two inch', specification: 'Full bore, flanged, class 150.', prices: { 'BID-1': '1,180.00', 'BID-2': '1,100.00', 'BID-5': '1,120.00' } },
  { id: 3, name: 'Stud bolt with two nuts', specification: 'M16 by 90, alloy steel.', prices: { 'BID-1': '2.10', 'BID-2': '2.35', 'BID-3': '2.00', 'BID-4': '2.05', 'BID-5': '2.60' } },
];

/** The permissions this section pretends the person may or may not have. */
const EDIT = 'demo.company.edit';
const DELETE = 'demo.company.delete';

type Scenario = 'normal' | 'slow' | 'error' | 'empty';

/**
 * The UI kit's "data" cards: every component of the shared library's data group in every variant and state, and a list screen put together
 * from them. Owned by that group; the page (ui-kit.html) only places it.
 *
 * The last card is a real list: its page, sort, search and filter live in the address of this page (`injectListQuery`), so Back, a refresh and
 * a copied link all work, and a made-up server answers after a short wait so that loading can be seen.
 */
@Component({
  selector: 'erp-kit-data',
  imports: [
    AddButton,
    Button,
    Card,
    DataCell,
    DataColumn,
    DataFooterCell,
    DataTable,
    DescriptionItem,
    DescriptionList,
    Disclosure,
    ExportButton,
    FilterBar,
    ListPage,
    Paginator,
    Radio,
    RowActions,
    SegmentedControl,
    Select,
    StatusBadge,
  ],
  templateUrl: './data-section.html',
  styleUrl: './data-section.scss',
  providers: [{ provide: PERMISSION_CHECKER, useExisting: forwardRef(() => KitDataSection) }],
})
export class KitDataSection implements PermissionChecker {
  protected readonly firstPage = COMPANIES.filter((found) => !found.deleted).slice(0, 5);
  protected readonly reloadingRows = this.firstPage.slice(0, 3);
  /** One of each tone: plain, inactive (muted), deleted (struck through) and the one that has just been saved. */
  protected readonly tones: readonly Company[] = [COMPANIES[0], COMPANIES[6], COMPANIES[3], COMPANIES[1]];
  protected readonly longText: readonly Company[] = [
    { ...COMPANIES[0], name: 'The Acme Trading and General Contracting Company, a Limited Liability Company of the Gulf Region and North Africa' },
    COMPANIES[1],
  ];
  protected readonly byId = (row: { readonly id: number }) => row.id;
  protected readonly statusOf = statusOf;

  /** The part this section plays: the person has only what the switches in "Row actions" give them. */
  private readonly granted = signal<ReadonlySet<string>>(new Set([EDIT]));
  protected readonly codes = { edit: EDIT, delete: DELETE };

  can(permission: string): boolean {
    return this.granted().has(permission);
  }

  protected has(permission: string): boolean {
    return this.granted().has(permission);
  }

  protected toggle(permission: string): void {
    this.granted.update((granted) => {
      const next = new Set(granted);
      if (!next.delete(permission)) {
        next.add(permission);
      }
      return next;
    });
  }

  // --- what a row can do ------------------------------------------------------------------------------------------------------

  /** What the last press of an action, an add or a retry was, said where it can be read. */
  protected readonly last = signal('Nothing pressed yet.');
  private readonly actionCache = new Map<number, readonly RowAction[]>();

  protected actionsOf(row: Company): readonly RowAction[] {
    let actions = this.actionCache.get(row.id);
    if (actions === undefined) {
      actions = [
        { id: 'view', label: 'View', icon: 'eye' },
        { id: 'edit', label: 'Edit', icon: 'pencil', hidden: row.deleted },
        row.active
          ? { id: 'deactivate', label: 'Deactivate', icon: 'ban', hidden: row.deleted }
          : { id: 'activate', label: 'Activate', icon: 'circle-check', hidden: row.deleted },
        { id: 'delete', label: 'Delete', icon: 'trash-2', tone: 'danger', hidden: row.deleted, disabled: row.branches > 0 ? 'It still has branches' : false },
        { id: 'restore', label: 'Restore', icon: 'undo-2', hidden: !row.deleted },
      ];
      this.actionCache.set(row.id, actions);
    }
    return actions;
  }

  protected run(action: string, row: Company): void {
    this.last.set(`${action} on ${row.name}.`);
  }

  protected readonly tone = (row: Company): RowTone | null => (row.deleted ? 'removed' : row.active ? null : 'muted');
  protected readonly toneOfDemo = (row: Company): RowTone | null => (row.id === 2 ? 'highlight' : this.tone(row));

  // The actions of the "Row actions" card.
  protected readonly plain: readonly RowAction[] = [
    { id: 'view', label: 'View', icon: 'eye' },
    { id: 'edit', label: 'Edit', icon: 'pencil' },
    { id: 'deactivate', label: 'Deactivate', icon: 'ban' },
    { id: 'delete', label: 'Delete', icon: 'trash-2', tone: 'danger' },
  ];
  protected readonly withReasons: readonly RowAction[] = [
    { id: 'view', label: 'View', icon: 'eye' },
    { id: 'edit', label: 'Edit', icon: 'pencil', disabled: 'It is locked while the year is closed' },
    { id: 'delete', label: 'Delete', icon: 'trash-2', tone: 'danger', disabled: 'It still has branches' },
  ];
  protected readonly guarded: readonly RowAction[] = [
    { id: 'view', label: 'View', icon: 'eye' },
    { id: 'edit', label: 'Edit', icon: 'pencil', permission: EDIT },
    { id: 'delete', label: 'Delete', icon: 'trash-2', tone: 'danger', permission: DELETE },
  ];

  // --- the sorted table ------------------------------------------------------------------------------------------------------

  protected readonly sort = signal<SortState | null>({ by: 'name', direction: 'asc' });
  protected readonly sortedRows = computed(() => sortCompanies(COMPANIES.slice(0, 8), this.sort()));
  /** The state of the demonstration tables that have rows to show. */
  protected readonly retries = signal(0);

  protected retry(): void {
    this.retries.update((count) => count + 1);
    this.last.set('Retry pressed.');
  }

  // --- the table with many columns -------------------------------------------------------------------------------------------

  protected readonly offers = OFFERS;
  protected readonly bidders = BIDDERS;
  private readonly offerChoices = signal<Readonly<Record<number, string>>>({ 1: 'BID-1', 2: 'BID-2', 3: 'BID-3' });
  protected readonly offerSums = computed(() => {
    const chosen = this.offerChoices();
    return [
      { label: 'Priced', of: (code: string) => `${OFFERS.filter((offer) => offer.prices[code] !== undefined).length} of ${OFFERS.length}` },
      { label: 'Chosen', of: (code: string) => String(OFFERS.filter((offer) => chosen[offer.id] === code).length) },
    ];
  });

  protected chosenOf(offer: Offer): string | undefined {
    return this.offerChoices()[offer.id];
  }

  protected choose(offer: Offer, code: string): void {
    this.offerChoices.update((now) => ({ ...now, [offer.id]: code }));
  }

  // --- the paginators --------------------------------------------------------------------------------------------------------

  protected readonly page = signal(3);
  protected readonly pageSize = signal(25);
  protected readonly phonePage = signal(2);

  // --- the filter bars -------------------------------------------------------------------------------------------------------

  protected readonly statusOptions: readonly SelectOption<string>[] = [
    { value: 'all', label: 'All companies' },
    { value: 'active', label: 'Active' },
    { value: 'inactive', label: 'Inactive' },
    { value: 'deleted', label: 'Deleted' },
  ];
  protected readonly kindOptions: readonly SegmentedOption<string>[] = [
    { value: 'any', label: 'Any' },
    { value: 'mine', label: 'Mine' },
    { value: 'shared', label: 'Shared' },
  ];

  protected readonly search = signal('');
  protected readonly status = signal<string | null>('all');
  protected readonly kind = signal<string | null>('any');
  protected readonly passedOn = signal<readonly string[]>([]);
  protected readonly active = computed(() => (this.search() === '' ? 0 : 1) + (this.status() === 'all' ? 0 : 1) + (this.kind() === 'any' ? 0 : 1));

  protected readonly narrowSearch = signal('acme');
  protected readonly narrowStatus = signal<string | null>('active');
  protected readonly narrowActive = computed(() => (this.narrowSearch() === '' ? 0 : 1) + (this.narrowStatus() === 'all' ? 0 : 1));

  protected searched(text: string): void {
    this.search.set(text);
    this.passedOn.update((all) => [text === '' ? '(nothing)' : `"${text}"`, ...all].slice(0, 4));
  }

  protected clearFilters(): void {
    this.search.set('');
    this.status.set('all');
    this.kind.set('any');
    this.passedOn.set([]);
  }

  protected clearNarrow(): void {
    this.narrowSearch.set('');
    this.narrowStatus.set('all');
  }

  // --- the list screen -------------------------------------------------------------------------------------------------------

  protected readonly query = injectListQuery({
    defaultSort: { by: 'name', direction: 'asc' },
    sortKeys: ['code', 'name', 'branches'],
    pageSize: 5,
    pageSizes: [5, 10, 25],
    filters: { status: { default: 'all', values: ['all', 'active', 'inactive', 'deleted'] } },
  });

  protected readonly scenario = signal<Scenario | null>('normal');
  protected readonly scenarios: readonly SegmentedOption<Scenario>[] = [
    { value: 'normal', label: 'Answers' },
    { value: 'slow', label: 'Slow' },
    { value: 'error', label: 'Fails' },
    { value: 'empty', label: 'Empty' },
  ];
  protected readonly loading = signal(true);
  protected readonly failure = signal<string | null>(null);
  protected readonly result = signal<Answer>(NOTHING);
  protected readonly highlighted = signal<number | null>(null);
  private readonly reloads = signal(0);

  protected readonly listTone = (row: Company): RowTone | null => (row.id === this.highlighted() ? 'highlight' : this.tone(row));

  constructor() {
    // The made-up server: it answers whatever the address asks for, after a wait, as the real one will.
    effect((onCleanup) => {
      const params = this.query.params();
      const scenario = this.scenario() ?? 'normal';
      this.reloads();

      this.loading.set(true);
      this.failure.set(null);
      const timer = setTimeout(
        () => {
          if (scenario === 'error') {
            this.loading.set(false);
            this.failure.set('The demonstration server is pretending to be down.');
            return;
          }

          const found = scenario === 'empty' ? NOTHING : answer(params);
          this.result.set(found);
          this.loading.set(false);
          // A link to a page that is not there any more (the list got shorter) goes to the last one.
          this.query.clampPage(found.pageCount);
        },
        scenario === 'slow' ? DEMO_SLOW_MS : DEMO_DELAY_MS,
      );
      onCleanup(() => clearTimeout(timer));
    });
  }

  protected reload(): void {
    this.reloads.update((count) => count + 1);
  }

  /** The row that "has just been saved" is the first on the page. */
  protected highlightFirst(): void {
    this.highlighted.set(this.result().items[0]?.id ?? null);
  }

  protected readonly parameters = computed(() => JSON.stringify(this.query.params(), null, 1));

  // --- the description list --------------------------------------------------------------------------------------------------

  protected readonly record = {
    code: 'ACME',
    name: 'Acme Trading',
    legalName: 'Acme Trading Company L.L.C.',
    email: 'accounts@acme.example',
    phone: null,
    website: 'https://www.acme.example/about/our-companies/acme-trading-company-limited-liability-company',
    country: 'United Arab Emirates',
    notes: 'Registered in Dubai in 2009.\nThe head office is in Business Bay.',
    branches: 4,
  };
}
