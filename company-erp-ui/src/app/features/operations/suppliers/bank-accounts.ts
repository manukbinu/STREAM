import { Component, computed, inject, input, output } from '@angular/core';
import { groupedIban } from '@erp/core/records';
import { AddButton, DataCell, DataColumn, DataTable, ModalService, RowActions, StatusBadge, type RowAction } from '@erp/ui';
import { lastValueFrom } from 'rxjs';
import { BankAccountDialog, type BankAccountDialogData } from './bank-account-dialog';
import type { BankAccount } from './supplier-models';

interface Row extends BankAccount {
  /** Where the row is in the list, which is how a row that has no id yet is told apart. */
  readonly index: number;
  readonly number: string;
}

/** While there are accounts exactly one is the default: the one just chosen, otherwise the one that already was, otherwise the first. */
export function withOneDefault(accounts: readonly BankAccount[], chosen: number | null = null): readonly BankAccount[] {
  const found = chosen ?? accounts.findIndex((account) => account.isDefault);
  const at = found >= 0 ? found : 0;
  return accounts.map((account, position) => ({ ...account, isDefault: position === at }));
}

/** The bank accounts of a supplier: a table with a row for each, added and changed in a small dialog. */
@Component({
  selector: 'erp-bank-accounts',
  imports: [AddButton, DataCell, DataColumn, DataTable, RowActions, StatusBadge],
  template: `
    @if (editable()) {
      <div class="actions">
        <erp-add-button label="Add bank account" (action)="edit(null)" />
      </div>
    }

    <erp-data-table label="Bank accounts" [rows]="rows()" [rowKey]="rowKey" emptyTitle="No bank accounts yet" emptyDescription="The accounts you pay this supplier on.">
      <erp-column id="accountName" header="Account name" primary>
        <ng-template erpCell let-row>
          <span class="name">
            {{ row.accountName }}
            @if (row.isDefault) {
              <erp-status-badge tone="info" label="Default" />
            }
          </span>
        </ng-template>
      </erp-column>
      <erp-column id="bankName" header="Bank">
        <ng-template erpCell let-row>{{ row.bankName }}</ng-template>
      </erp-column>
      <erp-column id="number" header="IBAN or account number">
        <ng-template erpCell let-row>{{ row.number }}</ng-template>
      </erp-column>
      <erp-column id="swiftCode" header="SWIFT" hideBelow="lg">
        <ng-template erpCell let-row>{{ row.swiftCode }}</ng-template>
      </erp-column>
      <erp-column id="currencyCode" header="Currency" hideBelow="md">
        <ng-template erpCell let-row>{{ row.currencyCode }}</ng-template>
      </erp-column>
      @if (editable()) {
        <erp-column id="actions" header="Actions" headerHidden width="fit" align="end">
          <ng-template erpCell let-row>
            <erp-row-actions [actions]="actionsOf(row)" [context]="row.accountName" (action)="act($event, row.index)" />
          </ng-template>
        </erp-column>
      }
    </erp-data-table>
  `,
  styles: `
    :host {
      display: grid;
      gap: var(--erp-space-3);
    }

    .actions {
      display: flex;
      justify-content: flex-end;
    }

    .name {
      display: inline-flex;
      flex-wrap: wrap;
      align-items: center;
      gap: var(--erp-space-2);
    }
  `,
})
export class BankAccounts {
  private readonly modals = inject(ModalService);

  readonly accounts = input.required<readonly BankAccount[]>();
  readonly editable = input(false);
  readonly accountsChange = output<readonly BankAccount[]>();

  protected readonly rows = computed<readonly Row[]>(() =>
    this.accounts().map((account, index) => ({ ...account, index, number: account.iban ? groupedIban(account.iban) : (account.accountNumber ?? '') })),
  );
  protected readonly rowKey = (row: Row): number => row.index;

  protected actionsOf(row: Row): readonly RowAction[] {
    return [
      { id: 'edit', label: 'Edit', icon: 'pencil' },
      { id: 'default', label: 'Make default', icon: 'check', hidden: row.isDefault },
      { id: 'remove', label: 'Remove', icon: 'trash-2', tone: 'danger' },
    ];
  }

  protected act(action: string, index: number): void {
    if (action === 'edit') {
      void this.edit(index);
    } else if (action === 'default') {
      this.accountsChange.emit(withOneDefault(this.accounts(), index));
    } else {
      this.accountsChange.emit(withOneDefault(this.accounts().filter((_, position) => position !== index)));
    }
  }

  protected async edit(index: number | null): Promise<void> {
    const account = index === null ? null : this.accounts()[index];
    const dialog = this.modals.open<BankAccountDialog, BankAccount, BankAccountDialogData>(BankAccountDialog, {
      title: account === null ? 'Add bank account' : 'Edit bank account',
      mode: account === null ? 'create' : 'edit',
      size: 'lg',
      data: { account, onlyOne: this.accounts().length === (account === null ? 0 : 1) },
    });

    const saved = await lastValueFrom(dialog.closed, { defaultValue: undefined });
    if (saved !== undefined && saved !== null) {
      const at = index ?? this.accounts().length;
      const next = index === null ? [...this.accounts(), saved] : this.accounts().map((old, position) => (position === index ? saved : old));
      this.accountsChange.emit(withOneDefault(next, saved.isDefault ? at : null));
    }
  }
}
