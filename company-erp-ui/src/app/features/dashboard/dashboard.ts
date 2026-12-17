import { Component, computed, inject } from '@angular/core';
import { rxResource } from '@angular/core/rxjs-interop';
import { Router, type Params } from '@angular/router';
import { ApiError, AuthService, WorkingContextStore } from '@erp/core';
import {
  Alert,
  BarList,
  Button,
  Card,
  DataCell,
  DataColumn,
  DataTable,
  DonutChart,
  EmptyState,
  Meter,
  PERMISSION_CHECKER,
  Page,
  PageHeader,
  RecordLink,
  RefreshButton,
  Skeleton,
  StatTile,
  StatusBadge,
  TrendChart,
  formatInstant,
  sharePercent,
  toInstant,
  type BarListItem,
  type DonutSegment,
  type IconName,
  type TrendSeries,
} from '@erp/ui';
import { DashboardApi } from './dashboard-api';
import { RFQ_STAGES, allRfqs, count, inProgress, leading, leftOut, shortDay, stageOf, things, type DashboardRfq, type DashboardRfqs, type DashboardSummary } from './dashboard-models';

/** The lists the figures count, and the right to open each: what the server asks for before it answers with a part (CompanyERP/BuildingBlocks/Contracts/Authorization). */
const LISTS = {
  rfqs: { route: '/operations/rfqs', view: 'operations.activity.rfqs.rfq.view' },
  customers: { route: '/operations/customers', view: 'operations.basic.customers.customer.view' },
  suppliers: { route: '/operations/suppliers', view: 'operations.basic.suppliers.supplier.view' },
  items: { route: '/procurement/items', view: 'procurement.basic.items.item.view' },
} as const;

type Part = keyof typeof LISTS;

/** How many bars a list of them shows: more than a person compares at a glance go into the sentence under it. */
const MOST_BARS = 8;

/** The three lists that are counted over time, in the order they are stacked in the graph, the one at the bottom first. */
const GROWING = ['suppliers', 'items', 'customers'] as const;
type Growing = (typeof GROWING)[number];

/**
 * The hues that tell kinds apart, in the one order in which neighbours can be told apart by everybody (`FigureTone`). A list takes the next of them
 * in the order above, among the lists the person may see, and keeps it everywhere on the page: on its tile and in the graph.
 */
const KIND_TONES = ['primary', 'accent', 'secondary'] as const;
type KindTone = (typeof KIND_TONES)[number];

const GROWING_NAMES: Readonly<Record<Growing, string>> = { suppliers: 'Suppliers', items: 'Items', customers: 'Customers' };

/** A figure the page leads with. */
interface Tile {
  readonly part: Part;
  readonly label: string;
  readonly icon: IconName;
  readonly tone: KindTone;
  /** The tile of the work in hand has its well filled; the tiles of the lists it draws on have theirs tinted. */
  readonly filled: boolean;
  readonly value: number | null;
  readonly hint: string | undefined;
  readonly route: string;
}

interface Bars {
  readonly rows: readonly BarListItem[];
  readonly caption: string | undefined;
}

interface Measure {
  readonly label: string;
  readonly value: number;
  readonly max: number;
  readonly figure: string;
  /** The short figure in the middle of the ring. */
  readonly emphasis: string;
  readonly tone: KindTone;
}

interface Ring {
  readonly figure: string;
  readonly segments: readonly DonutSegment[];
}

interface Trend {
  readonly points: readonly string[];
  readonly series: readonly TrendSeries[];
  readonly heading: string;
}

function rfqHint(rfqs: DashboardRfqs): string {
  if (rfqs.awaitingMyApproval > 0) {
    return `${count(rfqs.awaitingMyApproval)} waiting for your approval`;
  }
  if (allRfqs(rfqs) === 0) {
    return 'None yet';
  }
  return rfqs.sent > 0 ? `${count(rfqs.sent)} sent to suppliers` : 'None sent to suppliers yet';
}

/**
 * The page after signing in (docs/adr/0064): the working company at a glance. Four figures to start from; how the lists filled up over the last days and
 * what kinds of supplier there are; where the RFQs stand and the ones made last, and how many items say who supplies and who makes them; how the items
 * are sorted and where the suppliers are.
 *
 * It draws what it is told and decides nothing: every figure comes from one answer of the server, which counts each list the way that list reads it
 * and leaves out the parts this person may not open (a part that is null is not drawn). A figure is a link to the list it counts, narrowed to what
 * it stands for. No supplier is named here: suppliers are counted.
 *
 * The figures are a company's, and where a list follows the branch, the branch's: they are read again when the person works somewhere else.
 */
@Component({
  selector: 'erp-dashboard-page',
  imports: [Alert, BarList, Button, Card, DataCell, DataColumn, DataTable, DonutChart, EmptyState, Meter, Page, PageHeader, RecordLink, RefreshButton, Skeleton, StatTile, StatusBadge, TrendChart],
  templateUrl: './dashboard.html',
  styleUrl: './dashboard.scss',
})
export class DashboardPage {
  private readonly api = inject(DashboardApi);
  private readonly router = inject(Router);
  private readonly permissions = inject(PERMISSION_CHECKER);
  private readonly auth = inject(AuthService);
  protected readonly context = inject(WorkingContextStore);

  protected readonly lists = LISTS;
  protected readonly hasCompany = computed(() => this.context.selection().companyId !== null);
  /**
   * Whether there is a company to show the figures of: `chosen`; still being found out (`finding`); none the person was given (`none`, which is
   * nothing they can put right themselves); or one to pick (`choose`).
   */
  protected readonly place = computed<'chosen' | 'finding' | 'none' | 'choose'>(() => {
    if (this.hasCompany()) {
      return 'chosen';
    }

    const load = this.context.view().load;
    return load === 'loading' ? 'finding' : load === 'empty' ? 'none' : 'choose';
  });

  /** Another company, or another branch, is other figures. */
  private readonly figures = rxResource({
    params: () => (this.hasCompany() ? this.context.key() : undefined),
    stream: () => this.api.summary(),
  });

  protected readonly summary = computed<DashboardSummary | null>(() => (this.figures.hasValue() ? (this.figures.value() ?? null) : null));
  protected readonly loading = computed(() => this.figures.isLoading());
  protected readonly failure = computed(() => {
    const error = this.figures.error();
    return error === undefined ? null : ApiError.from(error).message;
  });

  /** Who the page greets, and whose figures these are. */
  protected readonly welcome = computed(() => {
    const name = this.auth.user()?.displayName;
    const company = this.context.company()?.name;
    const greeting = name ? `Welcome back, ${name}.` : 'Welcome back.';
    return company ? `${greeting} Here is where ${company} stands today.` : greeting;
  });

  /**
   * Which parts the page draws: the ones the server answered with, once it has; until then the ones the person may open, so that the figures
   * arrive in places that are already there and nothing jumps.
   */
  protected readonly shows = computed<Readonly<Record<Part, boolean>>>(() => {
    const summary = this.summary();
    const shown = (part: Part) => (summary === null ? this.permissions.can(LISTS[part].view) : summary[part] !== null);
    return { rfqs: shown('rfqs'), customers: shown('customers'), suppliers: shown('suppliers'), items: shown('items') };
  });
  protected readonly showsAnything = computed(() => Object.values(this.shows()).some(Boolean));

  /** The hue of each list the person may see: the next of the kinds' hues, in the order the lists are stacked in the graph. */
  private readonly tones = computed<Readonly<Record<Growing, KindTone>>>(() => {
    const shows = this.shows();
    const tones: Record<Growing, KindTone> = { suppliers: 'primary', items: 'accent', customers: 'secondary' };
    GROWING.filter((list) => shows[list]).forEach((list, index) => (tones[list] = KIND_TONES[index]));
    return tones;
  });

  protected readonly tiles = computed<readonly Tile[]>(() => {
    const summary = this.summary();
    const shows = this.shows();
    const tones = this.tones();
    const tiles: Tile[] = [];

    if (shows.rfqs) {
      const rfqs = summary?.rfqs ?? null;
      // The work in hand leads the row: the brand's own hue, filled. (A hue of its own could be any colour a person chose, and so the colour of the tile beside it.)
      tiles.push({ part: 'rfqs', label: 'RFQs in progress', icon: 'file-question', tone: 'primary', filled: true, route: LISTS.rfqs.route, value: rfqs && inProgress(rfqs), hint: rfqs ? rfqHint(rfqs) : undefined });
    }
    if (shows.customers) {
      const customers = summary?.customers ?? null;
      const hint = customers === null ? undefined : customers.total === 0 ? 'None yet' : customers.active === customers.total ? 'All active' : `${count(customers.active)} active`;
      tiles.push({ part: 'customers', label: 'Customers', icon: 'handshake', tone: tones.customers, filled: false, route: LISTS.customers.route, value: customers && customers.total, hint });
    }
    if (shows.suppliers) {
      const suppliers = summary?.suppliers ?? null;
      const hint =
        suppliers === null
          ? undefined
          : suppliers.total === 0
            ? 'None yet'
            : suppliers.manufacturers > 0
              ? things(suppliers.manufacturers, 'manufacturer', 'manufacturers')
              : suppliers.active === suppliers.total
                ? 'All active'
                : `${count(suppliers.active)} active`;
      tiles.push({ part: 'suppliers', label: 'Suppliers', icon: 'truck', tone: tones.suppliers, filled: false, route: LISTS.suppliers.route, value: suppliers && suppliers.total, hint });
    }
    if (shows.items) {
      const items = summary?.items ?? null;
      const hint =
        items === null
          ? undefined
          : items.mainGroups === 0
            ? items.total === 0
              ? 'None yet'
              : `${count(items.active)} active`
            : `In ${things(items.mainGroups, 'main group', 'main groups')}${items.subGroups > 0 ? ` and ${things(items.subGroups, 'sub group', 'sub groups')}` : ''}`;
      tiles.push({ part: 'items', label: 'Items', icon: 'package', tone: tones.items, filled: false, route: LISTS.items.route, value: items && items.total, hint });
    }

    return tiles;
  });

  // --- RFQs ---------------------------------------------------------------------------------------------------------------------

  protected readonly rfqTotal = computed(() => {
    const rfqs = this.summary()?.rfqs;
    return rfqs ? allRfqs(rfqs) : 0;
  });
  /** Each stage an RFQ goes through, with how many stand there, as a link to the list of exactly those. */
  protected readonly stages = computed(() => {
    const rfqs = this.summary()?.rfqs;
    return rfqs ? RFQ_STAGES.map((stage) => ({ ...stage, value: rfqs[stage.stage], queryParams: { status: stage.stage } })) : [];
  });
  /** Whose RFQs these are: an RFQ is its branch's. */
  protected readonly rfqScope = computed(() => {
    const branch = this.context.branch()?.name;
    return branch ? `The requests for quotation of ${branch}, by where they stand.` : 'The requests for quotation of the branches you work in, by where they stand.';
  });
  protected readonly waiting = computed(() => {
    const waiting = this.summary()?.rfqs?.awaitingMyApproval ?? 0;
    return waiting === 0 ? null : waiting === 1 ? '1 RFQ is waiting for your approval.' : `${count(waiting)} RFQs are waiting for your approval.`;
  });
  protected readonly waitingQuery: Params = { status: 'submitted' };
  protected readonly rfqKey = (rfq: DashboardRfq): number => rfq.id;
  protected readonly stageOf = stageOf;
  protected readonly made = (rfq: DashboardRfq): string => {
    const moment = toInstant(rfq.createdAt);
    return moment === null ? rfq.createdAt : formatInstant(moment);
  };

  // --- the lists over time, and the kinds of supplier ----------------------------------------------------------------------------

  /** How the lists the person may see filled up, one band for each, the suppliers at the bottom. */
  protected readonly trend = computed<Trend | null>(() => {
    const days = this.summary()?.growth?.days ?? [];
    if (days.length < 2) {
      return null;
    }

    const tones = this.tones();
    const series = GROWING.filter((list) => days.every((day) => day[list] !== null)).map(
      (list): TrendSeries => ({ label: GROWING_NAMES[list], tone: tones[list], values: days.map((day) => day[list] ?? 0) }),
    );
    return series.length === 0 ? null : { points: days.map((day) => shortDay(day.date)), series, heading: `Records over the last ${days.length} days` };
  });

  /**
   * What kinds of supplier there are: a ring of the categories. The two with most suppliers are named, and a third when something that is not a
   * category follows it in the ring (the third hue must never sit beside the first); the rest are "Other categories", and the suppliers of no
   * category are the part of the ring that is left empty.
   */
  protected readonly categories = computed<Ring | null>(() => {
    const suppliers = this.summary()?.suppliers;
    if (!suppliers || suppliers.total === 0) {
      return null;
    }

    const named = Math.min(suppliers.byCategory.length, suppliers.withoutCategory > 0 || suppliers.byCategory.length > KIND_TONES.length ? KIND_TONES.length : KIND_TONES.length - 1);
    const of = (value: number) => `${sharePercent(value, suppliers.total)} of the suppliers`;
    const segments: DonutSegment[] = suppliers.byCategory.slice(0, named).map((category, index) => ({
      label: category.name,
      value: category.count,
      tone: KIND_TONES[index],
      description: of(category.count),
      route: LISTS.suppliers.route,
      queryParams: { supplierCategoryId: category.id },
    }));

    const others = suppliers.byCategory.slice(named).reduce((sum, category) => sum + category.count, 0);
    if (others > 0) {
      segments.push({ label: 'Other categories', value: others, tone: 'neutral', description: of(others) });
    }
    if (suppliers.withoutCategory > 0) {
      segments.push({ label: 'No category', value: suppliers.withoutCategory, tone: 'muted', description: of(suppliers.withoutCategory) });
    }

    return { figure: count(suppliers.total), segments };
  });

  // --- items and suppliers ------------------------------------------------------------------------------------------------------

  protected readonly groupBars = computed<Bars | null>(() => {
    const items = this.summary()?.items;
    if (!items || items.byMainGroup.length === 0) {
      return null;
    }

    const top = leading(items.byMainGroup, MOST_BARS, (group) => group.count);
    return {
      rows: top.shown.map((group) => ({
        label: group.description,
        detail: group.number,
        value: group.count,
        description: `${sharePercent(group.count, items.total)} of the items`,
        route: LISTS.items.route,
        queryParams: { productGroupId: group.id },
      })),
      caption: leftOut(top, items.withoutGroup, {
        row: ['main group', 'main groups'],
        thing: ['item', 'items'],
        unplaced: (unplaced, number) => `${unplaced} ${number === 1 ? 'is' : 'are'} listed under no group.`,
      }),
    };
  });

  protected readonly countryBars = computed<Bars | null>(() => {
    const suppliers = this.summary()?.suppliers;
    if (!suppliers || suppliers.byCountry.length === 0) {
      return null;
    }

    const top = leading(suppliers.byCountry, MOST_BARS, (country) => country.count);
    return {
      rows: top.shown.map((country) => ({
        label: country.name,
        value: country.count,
        description: `${sharePercent(country.count, suppliers.total)} of the suppliers`,
        route: LISTS.suppliers.route,
        queryParams: { countryCode: country.code },
      })),
      caption: leftOut(top, suppliers.withoutCountry, {
        row: ['country', 'countries'],
        thing: ['supplier', 'suppliers'],
        unplaced: (unplaced, number) => `${unplaced} ${number === 1 ? 'has' : 'have'} no country set.`,
      }),
    };
  });

  /** How many of the items say who supplies them, and who makes them. */
  protected readonly coverage = computed<readonly Measure[] | null>(() => {
    const items = this.summary()?.items;
    if (!items || items.total === 0) {
      return null;
    }

    const measure = (label: string, value: number, tone: KindTone): Measure => ({
      label,
      value,
      max: items.total,
      figure: `${count(value)} of ${count(items.total)}`,
      emphasis: sharePercent(value, items.total),
      tone,
    });
    return [measure('Items that name a supplier', items.withSuppliers, 'primary'), measure('Items that name a manufacturer', items.withManufacturers, 'accent')];
  });

  protected reload(): void {
    this.figures.reload();
  }

  protected open(route: string, queryParams?: Params): void {
    void this.router.navigate([route], { queryParams });
  }
}
