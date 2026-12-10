import { Component, computed, inject, signal } from '@angular/core';
import { ApiError } from '@erp/core';
import { Alert, Button, FormActions, ModalFooter, PermissionTree, injectModal, type PermissionCatalog } from '@erp/ui';
import { firstValueFrom, forkJoin } from 'rxjs';
import type { EffectivePermission } from '../permission-models';
import { PermissionsApi } from '../permissions-api';

/** What the full-screen view of a person's effective permissions is opened with. */
export interface EffectiveViewData {
  readonly userId: number;
  /** The person's name, for what the matrix is called. */
  readonly name: string;
}

const NOTHING: PermissionCatalog = { actions: [], nodes: [] };

/**
 * What a person may do, as the permission matrix in its effective view (Stage 6): for each page and action a mark and a word (Allowed, Taken
 * away, Not given) and, to read or to point at, what decides it. It is the answer of the server for this person, from the same rules the
 * server enforces, so what is shown is what happens. It is a view: nothing in it changes anything, and its one button closes it.
 *
 * It is opened over the user's modal and reads what it shows itself, so it opens at once and says that it is loading; a failure is its words
 * and a way to try again.
 */
@Component({
  selector: 'erp-user-effective-view',
  imports: [Alert, Button, FormActions, ModalFooter, PermissionTree],
  template: `
    @if (failure(); as reason) {
      <erp-alert tone="danger" heading="What this person may do could not be loaded">
        {{ reason }}
        <erp-button size="sm" icon="refresh-cw" (action)="retry()">Try again</erp-button>
      </erp-alert>
    } @else {
      <erp-permission-tree mode="effective" [catalog]="catalog()" [effective]="rows()" [loading]="loading()" [label]="label()" />
    }

    <ng-template erpModalFooter>
      <erp-form-actions class="actions">
        <erp-button variant="primary" (action)="modal.requestClose()">Close</erp-button>
      </erp-form-actions>
    </ng-template>
  `,
  styles: `
    :host {
      display: block;
      min-width: 0;
    }

    .actions {
      flex: 1;
    }
  `,
})
export class UserEffectiveView {
  private readonly api = inject(PermissionsApi);
  protected readonly modal = injectModal<EffectiveViewData, void>();

  protected readonly catalog = signal<PermissionCatalog>(NOTHING);
  protected readonly rows = signal<readonly EffectivePermission[]>([]);
  protected readonly loading = signal(true);
  protected readonly failure = signal<string | null>(null);
  protected readonly label = computed(() => `What ${this.modal.data.name} may do`);

  constructor() {
    void this.load();
  }

  protected retry(): void {
    void this.load();
  }

  private async load(): Promise<void> {
    this.loading.set(true);
    this.failure.set(null);
    try {
      const { catalog, rows } = await firstValueFrom(forkJoin({ catalog: this.api.catalog(), rows: this.api.userEffective(this.modal.data.userId) }));
      this.catalog.set(catalog);
      this.rows.set(rows);
    } catch (error) {
      this.failure.set(ApiError.from(error).message);
    } finally {
      this.loading.set(false);
    }
  }
}
