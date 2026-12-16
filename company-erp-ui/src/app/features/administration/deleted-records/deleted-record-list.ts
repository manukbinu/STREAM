import { Component, computed, inject } from '@angular/core';
import { rxResource } from '@angular/core/rxjs-interop';
import { WorkingContextStore } from '@erp/core';
import {
  Button,
  DataCell,
  DataColumn,
  DataTable,
  EmptyState,
  FilterBar,
  LAST_DELETED_FIRST,
  ListPage,
  PERMISSION_CHECKER,
  Paginator,
  RecordLink,
  RowActions,
  Select,
  injectListQuery,
  injectRecordRouting,
  type RowAction,
  type SelectOption,
} from '@erp/ui';
import { catchError, forkJoin, map, of } from 'rxjs';
import { injectRecordList } from '@erp/core/records';
import { deletedRecordModal } from './deleted-record-modal';
import { DeletedRecordsApi } from './deleted-records-api';
import { deletedTypesFor, type DeletedRow, type DeletedType } from './deleted-types';

/**
 * Everything that has been deleted and can be brought back, one kind at a time (the choice says how many of each there are). A record opens
 * in full over the list, and is restored from there or from its row. A person sees the kinds, and the records, that their own permissions and
 * scope give them; branches, years and periods are those of the company they work in.
 */
@Component({
  selector: 'erp-deleted-record-list',
  imports: [Button, DataCell, DataColumn, DataTable, EmptyState, FilterBar, ListPage, Paginator, RecordLink, RowActions, Select],
  templateUrl: './deleted-record-list.html',
})
export class DeletedRecordList {
  private readonly api = inject(DeletedRecordsApi);
  private readonly checker = inject(PERMISSION_CHECKER);
  protected readonly context = inject(WorkingContextStore);

  protected readonly types = deletedTypesFor((code) => this.checker.can(code));

  protected readonly query = injectListQuery({
    defaultSort: LAST_DELETED_FIRST,
    sortKeys: ['deletedAt'],
    filters: { type: { default: this.types[0]?.key ?? '', values: this.types.map((type) => type.key) } },
  });

  protected readonly type = computed<DeletedType | null>(() => this.types.find((type) => type.key === this.query.filters.type()) ?? null);
  private readonly hasCompany = computed(() => this.context.selection().companyId !== null);
  protected readonly needsCompany = computed(() => this.type()?.needsCompany === true && !this.hasCompany());

  /** How many deleted records each kind has; a kind that cannot be counted (no company chosen) has no number. */
  private readonly counts = rxResource({
    params: () => ({ company: this.context.key(), hasCompany: this.hasCompany() }),
    stream: ({ params }) =>
      forkJoin(
        Object.fromEntries(
          this.types.map((type) => [
            type.key,
            type.needsCompany && !params.hasCompany
              ? of(null)
              : this.api.list(type, { page: 1, pageSize: 10 }).pipe(
                  map((page) => page.totalCount),
                  catchError(() => of(null)),
                ),
          ]),
        ),
      ),
  });

  protected readonly typeOptions = computed<readonly SelectOption<string>[]>(() => {
    const counts: Readonly<Record<string, number | null>> = this.counts.hasValue() ? this.counts.value() : {};
    return this.types.map((type) => {
      const count = counts[type.key];
      return { value: type.key, label: count === undefined || count === null ? type.plural : `${type.plural} (${count})` };
    });
  });

  protected readonly list = injectRecordList<DeletedRow>({
    api: {
      // The kind comes with the list's address, so rows are always asked of the kind the address names.
      list: (params) => this.api.list(this.type() as DeletedType, Object.fromEntries(Object.entries(params).filter(([name]) => name !== 'type'))),
      restore: (id) => this.api.restore(this.type() as DeletedType, id),
      // A deleted record is only ever restored here.
      activate: () => of(null),
      deactivate: () => of(null),
      remove: () => of(null),
    },
    query: this.query,
    noun: 'record',
    nameOf: (row) => this.type()?.nameOf(row) ?? 'Record',
    scope: () => (this.type() === null || this.needsCompany() ? null : `${this.type()?.key}:${this.context.key()}`),
    changed: () => this.afterRestore(),
  });

  protected readonly records = injectRecordRouting(deletedRecordModal, {
    onSaved: () => {
      this.list.reload();
      this.afterRestore();
    },
  });

  protected readonly rowKey = (row: DeletedRow): number => row.id;
  protected readonly codeOf = (row: DeletedRow): string => this.type()?.codeOf(row) ?? '';
  protected readonly nameOf = (row: DeletedRow): string => this.type()?.nameOf(row) ?? '';
  protected readonly secondOf = (row: DeletedRow): string => this.type()?.columns?.secondOf(row) ?? this.nameOf(row);

  private readonly actions = new WeakMap<DeletedRow, readonly RowAction[]>();

  /** The same array for the same row, which is what `erp-row-actions` wants. */
  protected actionsOf(row: DeletedRow): readonly RowAction[] {
    let actions = this.actions.get(row);
    if (actions === undefined) {
      actions = [
        { id: 'view', label: 'View', icon: 'eye' },
        { id: 'restore', label: 'Restore', icon: 'rotate-ccw', permission: this.type()?.permissions.restore },
      ];
      this.actions.set(row, actions);
    }
    return actions;
  }

  protected act(id: string, row: DeletedRow): void {
    if (id === 'view') {
      this.records.view(row.id);
    } else if (id === 'restore') {
      void this.list.run('restore', row);
    }
  }

  private afterRestore(): void {
    this.counts.reload();
    if (this.type()?.changesContext === true) {
      this.context.refreshSoon();
    }
  }
}
