import { Component, computed, effect, inject, resource, signal, untracked, viewChild } from '@angular/core';
import { rxResource } from '@angular/core/rxjs-interop';
import { ApiError, WorkingContextStore } from '@erp/core';
import {
  Button,
  DataCell,
  DataColumn,
  DataTable,
  DateRangePicker,
  FilterBar,
  KeysetPaginator,
  ListPage,
  Lookup,
  ModalService,
  MultiSelect,
  PERMISSION_CHECKER,
  RecordLink,
  RefreshButton,
  RowActions,
  Select,
  StatusBadge,
  Tooltip,
  formatInstant,
  formatInstantUtc,
  injectKeysetQuery,
  injectRecordRouting,
  isReversed,
  toInstant,
  type DateRange,
  type LookupResolve,
  type LookupSearch,
  type RowAction,
  type SelectOption,
} from '@erp/ui';
import { catchError, map, of } from 'rxjs';
import { ADMINISTRATION_PERMISSIONS } from '../permissions';
import { UsersApi } from '../users/users-api';
import { ActivityDeliveryBanner } from './activity-delivery-banner';
import { activityEntryModal } from './activity-entry-modal';
import { ActivityLogApi } from './activity-log-api';
import type { ActivityItem, ActivityPage } from './activity-models';
import { periodText, placeText, recordText } from './activity-names';
import { entityLabel, presentActivity, type ActivityPresentation } from './activity-types';
import { serviceName } from './delivery';
import { openRecordHistory } from './record-history';

/** An entry as a row of the table: what the cells say, worked out once for each. */
export interface ActivityRow {
  readonly item: ActivityItem;
  readonly kind: ActivityPresentation;
  /** When, in the person's own time with seconds, for the cell; and the same moment in UTC, for the pointer (nothing when the time could not be read). */
  readonly local: string;
  readonly utc: string;
  readonly iso: string | null;
  readonly who: string;
  readonly company: string | null;
  readonly branch: string | null;
  readonly period: string | null;
  /** The record the entry is about, in words, for the button that opens its history; nothing for an entry that is not about one. */
  readonly record: string | null;
  readonly source: string;
}

const VIEW: RowAction = { id: 'view', label: 'View', icon: 'eye' };
const ROW_ACTIONS: readonly RowAction[] = [VIEW];

/** The value of a filter that means "everything": the first option of each of the selects. */
const ALL = '';

/** Options with one that says "all" first, and the one the address holds if it is not among them (so that a link to something the list does not know still says what it is). */
function withAll(all: string, options: readonly SelectOption<string>[], current: string): readonly SelectOption<string>[] {
  const known = options.some((option) => option.value === current);
  return [{ value: ALL, label: all }, ...options, ...(current === ALL || known ? [] : [{ value: current, label: current }])];
}

const textOptions = (values: readonly string[] | undefined, label: (value: string) => string = (value) => value): readonly SelectOption<string>[] => (values ?? []).map((value) => ({ value, label: label(value) }));

/**
 * The activity log: everything that was done in the platform, who did it, where and when, and what it changed, newest first (Stage 7, docs/adr/0015,
 * 0028). Nothing here can be changed: it is read, filtered, paged and opened.
 *
 *  - **Filters**, all in the address (`injectKeysetQuery`): a search, the kinds of activity, module, section and kind of record, a person (a lookup over
 *    the people, for those who may read people), company, branch and financial period, and a range of days. What is chosen is the address, so a view of
 *    the log can be linked to and Back goes through it. The branches and periods offered are those of the company chosen, or, with none, of the company
 *    the person works in.
 *  - **Paging** has no page numbers and no total: "Older" and "Newer" go by the cursor the server gave, and the footer says which times are on screen.
 *  - **Opening an entry** is `?view=ID`, in the modal over the list; the record of a row opens that record's history in a modal.
 *  - **Delivery.** A service that is behind in delivering its entries is said at the top, because entries that are not here yet are not missing for good.
 */
@Component({
  selector: 'erp-activity-log-list',
  imports: [
    ActivityDeliveryBanner,
    Button,
    DataCell,
    DataColumn,
    DataTable,
    DateRangePicker,
    FilterBar,
    KeysetPaginator,
    ListPage,
    Lookup,
    MultiSelect,
    RecordLink,
    RefreshButton,
    RowActions,
    Select,
    StatusBadge,
    Tooltip,
  ],
  templateUrl: './activity-log-list.html',
  styleUrl: './activity-log-list.scss',
})
export class ActivityLogList {
  private readonly api = inject(ActivityLogApi);
  private readonly users = inject(UsersApi);
  private readonly context = inject(WorkingContextStore);
  private readonly permissions = inject(PERMISSION_CHECKER);
  private readonly modals = inject(ModalService);

  protected readonly query = injectKeysetQuery({
    filters: {
      userId: { numeric: true },
      companyId: { numeric: true },
      branchId: { numeric: true },
      financialPeriodId: { numeric: true },
      module: {},
      section: {},
      entity: {},
      from: { date: true, group: 'dates' },
      to: { date: true, group: 'dates' },
    },
    lists: { activityType: {} },
  });
  protected readonly records = injectRecordRouting(activityEntryModal);
  private readonly banner = viewChild(ActivityDeliveryBanner);

  // --- the page ---------------------------------------------------------------------------------------------------------------

  /** What to ask for: the address's, except that a range whose first day is after its last asks for nothing (the picker says what is wrong). */
  private readonly asked = computed(() => {
    const params = { ...this.query.params() };
    if (isReversed({ from: this.query.filters.from() || null, to: this.query.filters.to() || null })) {
      delete params['from'];
      delete params['to'];
    }
    return params;
  });

  private readonly resource = rxResource({ params: () => this.asked(), stream: ({ params }) => this.api.list(params) });
  /** The last page that came, which stays on screen while the next is asked for, so that the table does not flash empty on every filter. */
  private readonly loaded = signal<ActivityPage | null>(null);

  protected readonly loading = computed(() => this.resource.isLoading());
  protected readonly error = computed(() => {
    const error = this.resource.error();
    return error === undefined ? null : ApiError.from(error);
  });

  protected readonly rows = computed<readonly ActivityRow[]>(() => (this.loaded()?.items ?? []).map((item) => this.rowOf(item)));
  protected readonly hasOlder = computed(() => (this.loaded()?.olderCursor ?? '') !== '');
  /**
   * Anywhere but the newest page there is something newer: a page of its own, or the newest. A page that was reached by going newer, and that the server
   * says has nothing newer behind it, is the newest page, whatever the address says. An empty page reached from a cursor still offers the way back: a
   * cursor that leads nowhere (an entry that was delivered late takes its place in time, so pages move under a cursor) must never leave the person stuck.
   */
  protected readonly hasNewer = computed(() => {
    const cursor = this.query.cursor();
    const page = this.loaded();
    return cursor !== null && !(cursor.direction === 'after' && page !== null && page.items.length > 0 && page.newerCursor === null);
  });

  /** Where the person is, in words: how many entries, and the times of the newest and the oldest. */
  protected readonly summary = computed(() => {
    const page = this.loaded();
    if (page === null) {
      return '';
    }

    const items = page.items;
    if (items.length === 0) {
      return 'No entries';
    }

    const time = (item: ActivityItem): string => {
      const moment = toInstant(item.activityDateTime);
      return moment === null ? item.activityDateTime : formatInstant(moment, { seconds: true });
    };
    const newest = time(items[0]);
    const oldest = time(items[items.length - 1]);
    const count = `${items.length} ${items.length === 1 ? 'entry' : 'entries'}`;
    return items.length === 1 || newest === oldest ? `${count}, ${newest}` : `${count}, from ${newest} back to ${oldest}`;
  });

  // --- the filters ------------------------------------------------------------------------------------------------------------

  private readonly meta = rxResource({ stream: () => this.api.meta() });

  protected readonly typeOptions = computed(() => {
    const known = this.meta.hasValue() ? this.meta.value().activityTypes : [];
    const chosen = this.query.lists.activityType().filter((type) => !known.includes(type));
    return textOptions([...known, ...chosen], (type) => presentActivity(type).label);
  });
  protected readonly moduleOptions = computed(() => withAll('All modules', textOptions(this.meta.hasValue() ? this.meta.value().modules : []), this.query.filters.module()));
  protected readonly sectionOptions = computed(() => withAll('All sections', textOptions(this.meta.hasValue() ? this.meta.value().sections : []), this.query.filters.section()));
  protected readonly entityOptions = computed(() => withAll('All records', textOptions(this.meta.hasValue() ? this.meta.value().entities : [], entityLabel), this.query.filters.entity()));

  protected readonly companyOptions = computed(() => {
    const options = this.context.view().companies.map((company): SelectOption<string> => ({ value: String(company.id), label: company.label, description: company.description }));
    return withAll('All companies', options, this.query.filters.companyId());
  });

  /** The company whose branches and periods the selects offer: the one chosen in the filters, and with none, the one the person works in. */
  private readonly chosenCompany = computed(() => {
    const id = Number(this.query.filters.companyId());
    return Number.isInteger(id) && id > 0 ? id : null;
  });
  /** A company chosen in the filters that is not the one the person works in: the working context holds the lists of the latter only, so these are asked for. */
  private readonly otherCompany = computed(() => {
    const id = this.chosenCompany();
    return id !== null && id !== this.context.selection().companyId ? id : null;
  });
  private readonly otherLists = resource({ params: () => this.otherCompany() ?? undefined, loader: ({ params }) => this.context.optionsFor(params) });

  private readonly places = computed(() => {
    if (this.otherCompany() === null) {
      const view = this.context.view();
      return { branches: view.branches, periods: view.periods };
    }

    const answer = this.otherLists.hasValue() ? this.otherLists.value() : null;
    return answer?.ok === true ? { branches: answer.branches, periods: answer.periods } : { branches: [], periods: [] };
  });
  protected readonly branchOptions = computed(() =>
    withAll('All branches', this.places().branches.map((branch): SelectOption<string> => ({ value: String(branch.id), label: branch.label, description: branch.description })), this.query.filters.branchId()),
  );
  protected readonly periodOptions = computed(() =>
    withAll('All periods', this.places().periods.map((period): SelectOption<string> => ({ value: String(period.id), label: period.label, description: period.description })), this.query.filters.financialPeriodId()),
  );
  /** The names of the financial periods the screen knows, for the table. */
  private readonly periodNames = computed(() => new Map([...this.context.view().periods, ...this.places().periods].map((period) => [period.id, period.label] as const)));

  /** The person lookup is for those who may read people; for the others there is none, and the search still finds a person by their user name. */
  protected readonly canPickUser = computed(() => this.permissions.can(ADMINISTRATION_PERMISSIONS.user.view));
  protected readonly user = computed(() => (this.query.filters.userId() === '' ? null : Number(this.query.filters.userId())));
  protected readonly range = computed<DateRange>(() => ({ from: this.query.filters.from() || null, to: this.query.filters.to() || null }));

  protected readonly findUser: LookupSearch<number> = (term) =>
    this.users
      .list({ page: 1, pageSize: 10, search: term, sortBy: 'displayName', sortDirection: 'asc' })
      .pipe(map((result) => result.items.map((user) => ({ value: user.id, label: user.displayName, description: user.username }))));
  protected readonly resolveUser: LookupResolve<number> = (id) =>
    this.users.get(id).pipe(
      map((user) => ({ value: user.id, label: user.displayName, description: user.username })),
      catchError(() => of(null)),
    );

  protected readonly rowKey = (row: ActivityRow): number => row.item.id;
  protected readonly actions = ROW_ACTIONS;

  constructor() {
    effect(() => {
      if (this.resource.hasValue()) {
        const page = this.resource.value();
        untracked(() => {
          // Going newer from a page, and arriving at the newest, short of a page: an entry delivered late took its place in time while the person was
          // looking elsewhere, and the page that was left is not the one the cursor now leads to. The newest page, whole, is what they were going to.
          if (this.query.cursor()?.direction === 'after' && page.newerCursor === null && page.items.length < this.query.pageSize()) {
            this.query.newest(true);
          } else {
            this.loaded.set(page);
          }
        });
      }
    });

    // What could not be had is not shown under an error that says so: the rows of another question would be a lie.
    effect(() => {
      const error = this.error();
      untracked(() => {
        if (error !== null) {
          this.loaded.set(null);
          // A cursor the server does not understand (a link that was edited, or kept too long) is a place that does not exist: the list starts again.
          if (error.code === 'activity.bad_cursor') {
            this.query.newest(true);
          }
        }
      });
    });
  }

  // --- what the person does ---------------------------------------------------------------------------------------------------

  protected refresh(): void {
    this.resource.reload();
    this.banner()?.reload();
  }

  protected older(): void {
    const cursor = this.loaded()?.olderCursor;
    if (cursor) {
      this.query.older(cursor);
    }
  }

  /** The cursor of the page before this one, or, when the server says there is none, the newest page: the person is not on it, or there would be no Newer. */
  protected newer(): void {
    const cursor = this.loaded()?.newerCursor;
    if (cursor) {
      this.query.newer(cursor);
    } else {
      this.query.newest();
    }
  }

  protected setRange(range: DateRange | null): void {
    this.query.setFilter('from', range?.from ?? null);
    this.query.setFilter('to', range?.to ?? null);
  }

  protected setUser(id: number | null): void {
    this.query.setFilter('userId', id === null ? null : String(id));
  }

  protected act(id: string, row: ActivityRow): void {
    if (id === 'view') {
      this.records.view(row.item.id);
    }
  }

  protected showHistory(row: ActivityRow): void {
    const { entity, recordId } = row.item;
    if (entity !== null && recordId !== null) {
      void openRecordHistory(this.modals, { entity, recordId });
    }
  }

  private rowOf(item: ActivityItem): ActivityRow {
    const moment = toInstant(item.activityDateTime);
    return {
      item,
      kind: presentActivity(item.activityType),
      local: moment === null ? item.activityDateTime : formatInstant(moment, { seconds: true }),
      utc: moment === null ? '' : formatInstantUtc(moment),
      iso: moment?.toISOString() ?? null,
      who: item.username ?? 'System',
      company: placeText(item.companyId, item.companyName),
      branch: placeText(item.branchId, item.branchName),
      period: periodText(item, this.periodNames()),
      record: item.entity === null ? null : recordText(entityLabel(item.entity), null, item.recordId),
      source: serviceName(item.sourceService),
    };
  }
}
