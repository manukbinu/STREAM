import { Component, Injector, computed, inject, signal } from '@angular/core';
import { ApiError, CountryDirectory } from '@erp/core';
import {
  Button,
  DescriptionItem,
  DescriptionList,
  FormActions,
  FormSection,
  FormSpan,
  ModalFooter,
  ModalService,
  NotificationService,
  PERMISSION_CHECKER,
  formatInstant,
  injectRecordModal,
  toInstant,
} from '@erp/ui';
import { firstValueFrom } from 'rxjs';
import { ActivityLogApi } from '../activity-log/activity-log-api';
import { canOpenHistory, openRecordHistory } from '../activity-log/record-history';
import { ADMINISTRATION_PERMISSIONS } from '../permissions';
import type { DeletedRecord } from './deleted-record-modal';
import { DeletedRecordsApi } from './deleted-records-api';
import { logOf } from './deleted-types';

/**
 * One deleted record, in full, and the way to bring it back. Who deleted it and when come from the activity log, so they are shown to a person
 * who may read it. A restore that the server refuses (the code has been taken since, its company is gone) says why, and the record stays open.
 */
@Component({
  selector: 'erp-deleted-record-view',
  imports: [Button, DescriptionItem, DescriptionList, FormActions, FormSection, FormSpan, ModalFooter],
  template: `
    @if (mayReadLog) {
      <erp-form-section heading="Deletion">
        <erp-description-list erpFormSpan="full" columns="2">
          <erp-description-item label="Deleted by" [value]="deletion()?.by" />
          <erp-description-item label="Deleted on" [value]="deletion()?.on" />
        </erp-description-list>
      </erp-form-section>
    }

    <erp-form-section heading="Details">
      <erp-description-list erpFormSpan="full" columns="2">
        @for (field of fields(); track field[0]) {
          <erp-description-item [label]="field[0]" [value]="field[1]" />
        }
      </erp-description-list>
    </erp-form-section>

    <ng-template erpModalFooter>
      <erp-form-actions class="actions">
        @if (canShowHistory) {
          <erp-button variant="secondary" icon="history" (action)="showHistory()">History</erp-button>
        }
        <erp-button variant="secondary" (action)="context.modal.requestClose()">Close</erp-button>
        @if (record.row.isDeleted) {
          <erp-button variant="primary" icon="rotate-ccw" [permission]="record.type.permissions.restore" [loading]="restoring()" (action)="restore()">Restore</erp-button>
        }
      </erp-form-actions>
    </ng-template>
  `,
  styles: `
    .actions {
      flex: 1;
    }
  `,
})
export class DeletedRecordView {
  private readonly api = inject(DeletedRecordsApi);
  private readonly log = inject(ActivityLogApi);
  private readonly modals = inject(ModalService);
  private readonly injector = inject(Injector);
  private readonly notifications = inject(NotificationService);
  private readonly countries = inject(CountryDirectory);
  protected readonly context = injectRecordModal<DeletedRecord, boolean>();

  /** The record. It was read before this opened, so it is there. */
  protected readonly record = this.context.record as DeletedRecord;
  protected readonly mayReadLog = inject(PERMISSION_CHECKER).can(ADMINISTRATION_PERMISSIONS.activityLog.view);
  protected readonly canShowHistory = this.mayReadLog && canOpenHistory(this.context.modal.level);

  protected readonly restoring = signal(false);
  protected readonly deletion = signal<{ readonly by: string; readonly on: string } | null>(null);
  protected readonly fields = computed(() => this.record.type.fieldsOf(this.record.row, { countryName: (code) => this.countries.nameOf(code) }));

  constructor() {
    this.countries.reload();
    if (this.mayReadLog) {
      void this.readDeletion();
    }
  }

  protected showHistory(): void {
    const { type, row } = this.record;
    void openRecordHistory(this.modals, { entity: logOf(type, row).entity, recordId: String(row.id), name: type.nameOf(row) }, this.injector);
  }

  protected async restore(): Promise<void> {
    const { type, row } = this.record;
    this.restoring.set(true);
    try {
      await firstValueFrom(this.api.restore(type, row.id), { defaultValue: undefined });
      this.notifications.success(`${type.nameOf(row)} restored.`);
      this.context.modal.close(true);
    } catch (error) {
      this.notifications.error(ApiError.from(error).message);
    } finally {
      this.restoring.set(false);
    }
  }

  /** The last time it was deleted. A log that has no entry (yet), or cannot be read, leaves the two lines as "Not set". */
  private async readDeletion(): Promise<void> {
    try {
      const { entity, isDeletion } = logOf(this.record.type, this.record.row);
      const items = await firstValueFrom(this.log.recordHistory(entity, String(this.record.row.id)));
      const entry = [...items].reverse().find(isDeletion);
      if (entry !== undefined) {
        const moment = toInstant(entry.activityDateTime);
        this.deletion.set({ by: entry.username ?? 'System', on: moment === null ? entry.activityDateTime : formatInstant(moment, { style: 'long' }) });
      }
    } catch {
      // The details below are the record's own; they do not depend on the log.
    }
  }
}
