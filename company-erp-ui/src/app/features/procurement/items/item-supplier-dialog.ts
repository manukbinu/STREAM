import { Component, DestroyRef, Injector, afterNextRender, computed, effect, inject, signal, untracked } from '@angular/core';
import { takeUntilDestroyed, toSignal } from '@angular/core/rxjs-interop';
import { FormControl, FormGroup, ReactiveFormsModule } from '@angular/forms';
import { ApiError, LOCAL_MANUFACTURE, approvalName, manufacturerLabel, type ApprovalDetail, type ManufacturerChoice } from '@erp/core';
import { textOrNull } from '@erp/core/records';
import { Alert, Button, DataCell, DataColumn, DataTable, FormModal, RowActions, Select, TextInput, injectModal, type FormSaveResult, type RowAction, type SelectOption } from '@erp/ui';
import type { ItemSupplierDetail } from './item-models';
import { ItemsApi } from './items-api';

/** What the dialog is opened with. */
export interface ItemSupplierDialogData {
  /** The supplier, by its ID, and what it is approved for on the item so far. */
  readonly supplier: ItemSupplierDetail;
}

/** The choice that says local manufacture, among the manufacturers: no manufacturer is made for it. */
const LOCAL = 'local';
type Choice = number | typeof LOCAL;

const ACTIONS: readonly RowAction[] = [{ id: 'remove', label: 'Remove', icon: 'trash-2', tone: 'danger' }];

/** What tells one approval from another on the item: its manufacturer, or "local" (a manufacturer is approved once, and local manufacture once). */
const keyOf = (approval: ApprovalDetail): string => (approval.manufacturerId === null ? LOCAL : String(approval.manufacturerId));

/**
 * What a supplier is approved for on an item: the manufacturers it makes the item through, each with a remark, and local manufacture, which is no manufacturer. A manufacturer is chosen from
 * the ones the supplier deals in (it is said on the supplier's own window, on the Supplies tab), so one the supplier does not deal in cannot be named; a supplier that is itself a
 * manufacturer (of the Manufacturer category) deals in its own make as well, so it can be approved for itself; local manufacture is always on offer, once. Its Save puts the list on the supplier's row; the item's own Save keeps it. A supplier with nothing here is "not stated", which is allowed.
 */
@Component({
  selector: 'erp-item-supplier-dialog',
  imports: [ReactiveFormsModule, Alert, Button, DataCell, DataColumn, DataTable, FormModal, RowActions, Select, TextInput],
  template: `
    <erp-form-modal [form]="form" [save]="save">
      @if (failure(); as words) {
        <erp-alert tone="warning" heading="The manufacturers this supplier deals in could not be loaded">
          {{ words }}
          <erp-button size="sm" icon="refresh-cw" (action)="load()">Try again</erp-button>
        </erp-alert>
      }

      <erp-select
        label="Add what it is approved for"
        placeholder="Choose a manufacturer, or local manufacture"
        hint="Only the manufacturers this supplier deals in can be chosen: say so on its own window, on the Supplies tab. A supplier that is itself a manufacturer can also be approved for its own make."
        searchable
        [options]="choices()"
        [loading]="loading()"
        [emptyText]="emptyText"
        [(value)]="picked"
      />

      <erp-data-table
        label="What this supplier is approved for"
        [rows]="rows()"
        [rowKey]="rowKey"
        emptyTitle="Not stated"
        emptyDescription="Nothing is said of which manufacturer this supplier makes this item through. That is allowed."
      >
        <erp-column id="manufacturer" header="Manufacturer" primary>
          <ng-template erpCell let-row>{{ name(row) }}</ng-template>
        </erp-column>
        <erp-column id="remarks" header="Remarks">
          <ng-template erpCell let-row>
            <erp-text-input
              size="sm"
              maxlength="500"
              autocomplete="off"
              [ariaLabel]="'Remarks for ' + name(row)"
              [value]="row.remarks ?? ''"
              (valueChange)="setRemarks(row, $event)"
            />
          </ng-template>
        </erp-column>
        <erp-column id="actions" header="Actions" headerHidden width="fit" align="end">
          <ng-template erpCell let-row>
            <erp-row-actions [actions]="actions" [context]="name(row)" (action)="remove(row)" />
          </ng-template>
        </erp-column>
      </erp-data-table>
    </erp-form-modal>
  `,
})
export class ItemSupplierDialog {
  private readonly api = inject(ItemsApi);
  private readonly injector = inject(Injector);
  private readonly destroyRef = inject(DestroyRef);
  private readonly data = injectModal<ItemSupplierDialogData>().data;

  protected readonly actions = ACTIONS;
  protected readonly emptyText = 'This supplier is not said to deal in any manufacturer yet.';

  protected readonly form = new FormGroup({
    approvals: new FormControl<readonly ApprovalDetail[]>(this.data.supplier.approvals, { nonNullable: true }),
  });
  /** What the table shows: what the form holds, which every change to it replaces. */
  protected readonly rows = toSignal(this.form.controls.approvals.valueChanges, { initialValue: this.form.controls.approvals.value });

  /** What the supplier deals in: null until it has come. */
  private readonly manufacturers = signal<readonly ManufacturerChoice[] | null>(null);
  protected readonly failure = signal<string | null>(null);
  protected readonly loading = computed(() => this.manufacturers() === null && this.failure() === null);

  /** What can still be chosen: local manufacture, and the manufacturers the supplier deals in, each once. */
  protected readonly choices = computed<readonly SelectOption<Choice>[]>(() => {
    const taken = new Set(this.rows().map(keyOf));
    const local: SelectOption<Choice>[] = taken.has(LOCAL) ? [] : [{ value: LOCAL, label: LOCAL_MANUFACTURE }];
    const manufacturers = (this.manufacturers() ?? [])
      .filter((choice) => !taken.has(String(choice.id)))
      .map((choice): SelectOption<Choice> => ({ value: choice.id, label: manufacturerLabel(choice), ...(choice.countryCode ? { description: choice.countryCode } : {}) }));
    return [...local, ...manufacturers];
  });

  /** The choice just made: it goes into the table, and the box is emptied for the next one. */
  protected readonly picked = signal<Choice | null>(null);

  protected readonly rowKey = keyOf;
  protected readonly name = approvalName;

  constructor() {
    this.load();

    effect(() => {
      const choice = this.picked();
      if (choice === null) {
        return;
      }

      untracked(() => {
        this.add(choice);
        // The box is emptied once it has been shown holding the choice: emptied at once, what the binding says would not have changed, and the box would keep it.
        afterNextRender(() => this.picked.set(null), { injector: this.injector });
      });
    });
  }

  /** Asks for the manufacturers the supplier deals in. A supplier that the person may not see, or a server that does not answer, is said above the box. */
  protected load(): void {
    this.failure.set(null);
    this.api
      .manufacturersOfSupplier(this.data.supplier.id)
      .pipe(takeUntilDestroyed(this.destroyRef))
      .subscribe({
        next: (found) => this.manufacturers.set(found),
        error: (error: unknown) => this.failure.set(ApiError.from(error).message),
      });
  }

  protected setRemarks(row: ApprovalDetail, remarks: string | null): void {
    this.set(this.rows().map((approval) => (keyOf(approval) === keyOf(row) ? { ...approval, remarks } : approval)));
  }

  protected remove(row: ApprovalDetail): void {
    this.set(this.rows().filter((approval) => keyOf(approval) !== keyOf(row)));
  }

  private add(choice: Choice): void {
    const approval: ApprovalDetail =
      choice === LOCAL
        ? { manufacturerId: null, manufacturer: null, remarks: null }
        : { manufacturerId: choice, manufacturer: this.labelOf(choice), remarks: null };

    if (!this.rows().some((existing) => keyOf(existing) === keyOf(approval))) {
      this.set([...this.rows(), approval]);
    }
  }

  /** The label the table says a manufacturer by: the one the server gave it. */
  private labelOf(id: number): string {
    const found = (this.manufacturers() ?? []).find((choice) => choice.id === id);
    return found === undefined ? String(id) : manufacturerLabel(found);
  }

  private set(approvals: readonly ApprovalDetail[]): void {
    this.form.controls.approvals.setValue(approvals);
    this.form.controls.approvals.markAsDirty();
  }

  protected readonly save = (value: ReturnType<typeof this.form.getRawValue>): Promise<FormSaveResult<readonly ApprovalDetail[]>> =>
    Promise.resolve({
      ok: true,
      // A remark of nothing but spaces is no remark.
      value: value.approvals.map((approval) => ({ ...approval, remarks: textOrNull(approval.remarks) })),
    });
}
