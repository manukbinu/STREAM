import { Component, Injector, computed, inject } from '@angular/core';
import { WorkingContextStore } from '@erp/core';
import {
  Button,
  DescriptionItem,
  DescriptionList,
  Disclosure,
  FormActions,
  FormSection,
  FormSpan,
  ModalFooter,
  ModalService,
  PERMISSION_CHECKER,
  StatusBadge,
  formatInstant,
  formatInstantUtc,
  injectRecordModal,
  toInstant,
} from '@erp/ui';
import { ADMINISTRATION_PERMISSIONS } from '../permissions';
import { ActivityChanges } from './activity-changes';
import { contextChangeOf, recordNameOf } from './activity-context';
import type { ActivityDetail } from './activity-models';
import { periodText, placeText, recordText } from './activity-names';
import { entityLabel, presentActivity } from './activity-types';
import { serviceName } from './delivery';
import { canOpenHistory, openRecordHistory } from './record-history';

/**
 * One entry of the log, read: what happened and when (in the person's own time, and in UTC), who did it, where, which record it is about, and what it
 * changed, with the details of the request behind a disclosure for whoever has to chase it in the logs. It is a view of something that cannot be changed,
 * so its one button closes it, and the record link opens the history of the record it is about (unless this is already the second modal over the page).
 */
@Component({
  selector: 'erp-activity-entry-view',
  imports: [ActivityChanges, Button, DescriptionItem, DescriptionList, Disclosure, FormActions, FormSection, FormSpan, ModalFooter, StatusBadge],
  templateUrl: './activity-entry-view.html',
  styleUrl: './activity-entry-view.scss',
})
export class ActivityEntryView {
  private readonly modals = inject(ModalService);
  private readonly injector = inject(Injector);
  private readonly permissions = inject(PERMISSION_CHECKER);
  private readonly workingContext = inject(WorkingContextStore);
  protected readonly context = injectRecordModal<ActivityDetail, void>();

  /** The entry. It was read before this opened, so it is there. */
  protected readonly entry = this.context.record as ActivityDetail;

  private readonly periodNames = computed(() => new Map(this.workingContext.view().periods.map((period) => [period.id, period.label] as const)));

  /** Everything the template says, worked out once. */
  protected readonly view = computed(() => {
    const entry = this.entry;
    const moment = toInstant(entry.activityDateTime);
    const change = contextChangeOf(entry);
    const recordName = recordNameOf(entry);
    const entity = entityLabel(entry.entity);
    return {
      kind: presentActivity(entry.activityType),
      local: moment === null ? entry.activityDateTime : formatInstant(moment, { seconds: true, style: 'long' }),
      utc: moment === null ? null : formatInstantUtc(moment, { style: 'long' }),
      iso: moment?.toISOString() ?? null,
      who: entry.username ?? 'System',
      userId: entry.userId,
      source: serviceName(entry.sourceService),
      company: placeText(entry.companyId, entry.companyName),
      branch: placeText(entry.branchId, entry.branchName),
      // An entry about a change of context is filed under the context the person chose, so what it knows of the period is the new one.
      period: periodText(entry, this.periodNames(), change?.to.financialPeriod),
      where: [entry.module, entry.section].filter((part) => part !== null && part !== '').join(' › '),
      record: entry.entity === null ? null : recordText(entity, recordName, entry.recordId),
    };
  });

  /** The history of the record is there for a person who may read the log (the person is here, so they do), and while another modal can be opened. */
  protected readonly canShowHistory = computed(
    () => this.entry.entity !== null && this.entry.recordId !== null && this.permissions.can(ADMINISTRATION_PERMISSIONS.activityLog.view) && canOpenHistory(this.context.modal.level),
  );

  protected showHistory(): void {
    void openRecordHistory(this.modals, { entity: this.entry.entity as string, recordId: this.entry.recordId as string, name: recordNameOf(this.entry) }, this.injector);
  }
}
