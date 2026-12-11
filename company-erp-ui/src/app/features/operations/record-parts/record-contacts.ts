import { Component, computed, inject, input, output } from '@angular/core';
import { AddButton, DataCell, DataColumn, DataTable, ModalService, RowActions, type RowAction } from '@erp/ui';
import { lastValueFrom } from 'rxjs';
import { ContactDialog, type ContactDialogData } from './contact-dialog';
import type { ContactRow } from './record-rows';

interface Row extends ContactRow {
  /** Where the row is in the list, which is how a row that has no id yet is told apart. */
  readonly index: number;
}

const ACTIONS: readonly RowAction[] = [
  { id: 'edit', label: 'Edit', icon: 'pencil' },
  { id: 'remove', label: 'Remove', icon: 'trash-2', tone: 'danger' },
];

/** The points of contact of a record: a table with a row for each, added and changed in a small dialog. */
@Component({
  selector: 'erp-record-contacts',
  imports: [AddButton, DataCell, DataColumn, DataTable, RowActions],
  template: `
    @if (editable()) {
      <div class="actions">
        <erp-add-button label="Add contact" (action)="edit(null)" />
      </div>
    }

    <erp-data-table label="Points of contact" [rows]="rows()" [rowKey]="rowKey" emptyTitle="No contacts yet" [emptyDescription]="emptyDescription()">
      <erp-column id="name" header="Name" primary>
        <ng-template erpCell let-row>{{ row.name }}</ng-template>
      </erp-column>
      <erp-column id="number" header="Number">
        <ng-template erpCell let-row>{{ row.number }}</ng-template>
      </erp-column>
      <erp-column id="designation" header="Designation">
        <ng-template erpCell let-row>{{ row.designation }}</ng-template>
      </erp-column>
      <erp-column id="email" header="Email">
        <ng-template erpCell let-row>{{ row.email }}</ng-template>
      </erp-column>
      @if (editable()) {
        <erp-column id="actions" header="Actions" headerHidden width="fit" align="end">
          <ng-template erpCell let-row>
            <erp-row-actions [actions]="actions" [context]="row.name" (action)="act($event, row.index)" />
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
  `,
})
export class RecordContacts {
  private readonly modals = inject(ModalService);

  readonly contacts = input.required<readonly ContactRow[]>();
  /** What the empty table says: who these people are. */
  readonly emptyDescription = input.required<string>();
  readonly editable = input(false);
  readonly contactsChange = output<readonly ContactRow[]>();

  protected readonly actions = ACTIONS;
  protected readonly rows = computed<readonly Row[]>(() => this.contacts().map((contact, index) => ({ ...contact, index })));
  protected readonly rowKey = (row: Row): number => row.index;

  protected act(action: string, index: number): void {
    if (action === 'edit') {
      void this.edit(index);
    } else {
      this.contactsChange.emit(this.contacts().filter((_, position) => position !== index));
    }
  }

  protected async edit(index: number | null): Promise<void> {
    const contact = index === null ? null : this.contacts()[index];
    const dialog = this.modals.open<ContactDialog, ContactRow, ContactDialogData>(ContactDialog, {
      title: contact === null ? 'Add contact' : 'Edit contact',
      mode: contact === null ? 'create' : 'edit',
      size: 'md',
      data: { contact },
    });

    const saved = await lastValueFrom(dialog.closed, { defaultValue: undefined });
    if (saved !== undefined && saved !== null) {
      this.contactsChange.emit(index === null ? [...this.contacts(), saved] : this.contacts().map((old, position) => (position === index ? saved : old)));
    }
  }
}
