import { DatePipe, NgTemplateOutlet } from '@angular/common';
import { Component, Injector, computed, inject, signal } from '@angular/core';
import { takeUntilDestroyed, toSignal } from '@angular/core/rxjs-interop';
import { FormControl, FormGroup, ReactiveFormsModule, Validators } from '@angular/forms';
import { ActivatedRoute } from '@angular/router';
import { ApiError, WorkingContextStore } from '@erp/core';
import {
  ActionButton,
  Alert,
  Button,
  Checkbox,
  DataCell,
  DataColumn,
  DataTable,
  DatePicker,
  DescriptionItem,
  DescriptionList,
  FormModal,
  FormSection,
  FormSpan,
  ModalService,
  NotificationService,
  PERMISSION_CHECKER,
  RecordModals,
  RowActions,
  SegmentedControl,
  StatusBadge,
  Tab,
  TabContent,
  Tabs,
  TextInput,
  addDays,
  addMonths,
  formatDate,
  injectRecordModal,
  isDateOnly,
  type FormSaveResult,
  type RowAction,
  type SegmentedOption,
} from '@erp/ui';
import { firstValueFrom } from 'rxjs';
import { canOpenHistory, openRecordHistory } from '../../activity-log/record-history';
import { requiredText, trimmed } from '../../data/validators';
import { ADMINISTRATION_PERMISSIONS } from '../../permissions';
import { financialPeriodModal } from '../financial-periods/financial-period-modal';
import type { FinancialPeriodSummary } from '../financial-periods/financial-period-models';
import { FinancialPeriodsApi } from '../financial-periods/financial-periods-api';
import { saveFinancial } from '../financial-save';
import { editableFields, lifecycleActions, lifecycleBadge, lifecycleRowActions, type LifecycleAction, type LifecycleActionId } from '../lifecycle';
import { injectLifecycleCommands } from '../lifecycle-commands';
import type { FinancialYearDetail, PeriodPattern } from './financial-year-models';
import { FinancialYearsApi } from './financial-years-api';

const CODE_PATTERN = /^[A-Za-z0-9_-]+$/;

const PERMISSIONS = ADMINISTRATION_PERMISSIONS.financialYear;
const PERIOD_PERMISSIONS = ADMINISTRATION_PERMISSIONS.financialPeriod;

const PATTERNS: readonly SegmentedOption<PeriodPattern>[] = [
  { value: 'monthly', label: 'Monthly' },
  { value: 'quarterly', label: 'Quarterly' },
  { value: 'none', label: 'None' },
];

/** Why a record that cannot be changed in the status it is in cannot be, in a sentence. */
const WHY: Readonly<Record<string, string>> = {
  Open: 'An open year can only be renamed.',
  Closed: 'A closed year cannot be changed. Reopen it to make changes.',
  Locked: 'A locked year cannot be changed. Reopen it to make changes.',
};

const VIEW_PERIOD: RowAction = { id: 'view', label: 'View', icon: 'eye' };

/**
 * A financial year: opened in the record modal to add one, change it or look at it (docs/adr/0015). Adding asks for its code and name, its first and last
 * day, and how its periods are made: one for each month, one for each quarter, or none, to be added by hand. Changing and looking have two tabs:
 * **Details** and **Periods**, the periods of the year with where each stands and, for a person who may, the actions that move each along. A period is
 * opened from there as a record of its own.
 *
 * What may be changed depends on where the year stands (docs/adr/0017): everything while it is a Draft, only the name while it is Open, nothing once it is
 * Closed or Locked; a sentence says so. The record's own actions, Open, Close, Lock and Reopen (which asks why), are in the footer for a person who holds
 * them: they act on the year as it was saved, so they wait while there is something typed that is not, and a year that has been moved along closes the modal.
 */
@Component({
  selector: 'erp-financial-year-form',
  imports: [
    ReactiveFormsModule,
    NgTemplateOutlet,
    ActionButton,
    Alert,
    Button,
    Checkbox,
    DataCell,
    DataColumn,
    DataTable,
    DatePicker,
    DatePipe,
    DescriptionItem,
    DescriptionList,
    FormModal,
    FormSection,
    FormSpan,
    RowActions,
    SegmentedControl,
    StatusBadge,
    Tab,
    TabContent,
    Tabs,
    TextInput,
  ],
  templateUrl: './financial-year-form.html',
})
export class FinancialYearForm {
  private readonly api = inject(FinancialYearsApi);
  private readonly periodsApi = inject(FinancialPeriodsApi);
  private readonly permissions = inject(PERMISSION_CHECKER);
  private readonly workingContext = inject(WorkingContextStore);
  private readonly notifications = inject(NotificationService);
  private readonly recordModals = inject(RecordModals);
  private readonly modals = inject(ModalService);
  private readonly injector = inject(Injector);
  private readonly route = inject(ActivatedRoute);
  protected readonly context = injectRecordModal<FinancialYearDetail, FinancialYearDetail>();

  protected readonly creating = this.context.mode === 'create';
  protected readonly record = this.context.record;
  protected readonly busy = this.context.modal.busy;
  protected readonly dirty = this.context.modal.dirty;
  protected readonly patterns = PATTERNS;

  /** What the status lets a person change (everything in create). */
  private readonly editable = this.record === null ? 'all' : editableFields(this.record.status);
  /** Nothing is said of a save that sends nothing: a year that is Closed or Locked has nothing in it to save. */
  protected readonly successMessage = this.creating ? 'Financial year added.' : this.editable === 'none' ? undefined : 'Financial year saved.';
  protected readonly fieldsLocked = this.editable !== 'all';
  protected readonly nameLocked = this.editable === 'none';
  /** The sentence that says why something is read-only, while editing. */
  protected readonly why = this.context.mode === 'edit' && this.record !== null ? (WHY[this.record.status] ?? null) : null;

  protected readonly canEdit = computed(() => this.permissions.can(PERMISSIONS.edit) && this.editable !== 'none' && this.record?.isDeleted !== true);
  /** The periods are listed to a person who may see periods at all. */
  protected readonly canViewPeriods = computed(() => this.permissions.can(PERIOD_PERMISSIONS.view));
  /** The history of the year is read from the activity log: for a person who may read it, over a year that exists, and while there is a modal to spare. */
  protected readonly canShowHistory = computed(() => this.record !== null && this.permissions.can(ADMINISTRATION_PERMISSIONS.activityLog.view) && canOpenHistory(this.context.modal.level));

  /** The tab that is shown: `?tab=periods` asks for the second. */
  protected readonly tab = signal<string | null>(this.route.snapshot.queryParamMap.get('tab') === 'periods' ? 'periods' : 'details');

  protected readonly periods = signal<readonly FinancialPeriodSummary[]>(this.record?.periods ?? []);

  protected readonly form = new FormGroup({
    code: new FormControl('', { nonNullable: true, validators: [requiredText, Validators.maxLength(30), trimmed(Validators.pattern(CODE_PATTERN))] }),
    name: new FormControl('', { nonNullable: true, validators: [requiredText, Validators.maxLength(200)] }),
    startDate: new FormControl<string | null>(null, { validators: [Validators.required] }),
    endDate: new FormControl<string | null>(null, { validators: [Validators.required] }),
    periodPattern: new FormControl<PeriodPattern>('monthly', { nonNullable: true }),
    isActive: new FormControl(true, { nonNullable: true }),
  });

  private readonly startValue = toSignal(this.form.controls.startDate.valueChanges, { initialValue: this.form.controls.startDate.value });
  /** A year ends after it begins: the day after the start is the earliest it can end. */
  protected readonly endMin = computed(() => {
    const start = this.startValue();
    return isDateOnly(start) ? addDays(start, 1) : null;
  });

  protected readonly badge = this.record === null ? null : lifecycleBadge(this.record.status);

  /** The actions of the life cycle that apply to this year, as far as the person may do them. */
  protected readonly footerActions = computed<readonly LifecycleAction[]>(() =>
    this.record === null || this.record.isDeleted ? [] : lifecycleActions(this.record.status, (code) => this.permissions.can(code), PERMISSIONS),
  );

  /** The year itself: it closes the modal when it has been moved along, and the list that opened it is told once, there. */
  private readonly yearCommands = injectLifecycleCommands({ api: this.api, noun: 'year', changed: () => undefined });
  /** One of its periods, from the Periods tab: the modal stays, and its table, the list and the header are brought up to date. */
  private readonly periodCommands = injectLifecycleCommands({
    api: this.periodsApi,
    noun: 'period',
    changed: () => {
      void this.reloadPeriods();
      void this.workingContext.refreshNow();
      this.workingContext.refreshSoon();
    },
    stale: () => void this.reloadPeriods(),
  });

  constructor() {
    const year = this.record;
    if (year !== null) {
      this.form.patchValue({ code: year.code, name: year.name, startDate: year.startDate, endDate: year.endDate, isActive: year.isActive });
    }

    if (this.creating) {
      // A year is twelve months unless the person says otherwise: the end is suggested from the start, as long as they have not written it.
      this.form.controls.startDate.valueChanges.pipe(takeUntilDestroyed()).subscribe((start) => {
        const end = this.form.controls.endDate;
        if (isDateOnly(start) && end.pristine) {
          end.setValue(addDays(addMonths(start, 12), -1));
        }
      });
    }
  }

  protected readonly save = (value: ReturnType<typeof this.form.getRawValue>): Promise<FormSaveResult<FinancialYearDetail>> => {
    const year = this.record;
    if (year !== null && this.editable === 'none') {
      // Nothing about it can be changed in this status: there is nothing to send, and what is shown stands.
      return Promise.resolve({ ok: true, value: year });
    }

    const body = {
      code: value.code.trim(),
      name: value.name.trim(),
      startDate: value.startDate as string,
      endDate: value.endDate as string,
      isActive: value.isActive,
    };
    const call = year === null ? this.api.create({ ...body, periodPattern: value.periodPattern }) : this.api.update(year.id, { ...body, version: year.version });
    return saveFinancial(call, {
      onStale: () => {
        this.notifications.warning('Someone else changed this year while you were editing it, so it has been opened again as it is now. Check it and make your change again.');
        this.context.requestEdit();
      },
    });
  };

  /** What was done to the year, from its being made to now: opened in a modal over this one. */
  protected showHistory(): void {
    const year = this.record;
    if (year !== null) {
      void openRecordHistory(this.modals, { entity: 'FinancialYear', recordId: String(year.id), name: year.name }, this.injector);
    }
  }

  /** Opens, closes, locks or reopens the year, as saved. When it has been done the modal closes with the year, and the list that opened it loads again. */
  protected async run(action: LifecycleAction): Promise<void> {
    const year = this.record;
    if (year === null) {
      return;
    }

    const outcome = await this.yearCommands.run(action.id, { id: year.id, name: year.name });
    if (outcome.ok) {
      this.context.modal.close((outcome.record as FinancialYearDetail | null) ?? year);
    }
  }

  // --- the Periods tab ------------------------------------------------------------------------------------------------------------

  protected readonly periodKey = (period: FinancialPeriodSummary): number => period.id;
  protected readonly periodTone = (period: FinancialPeriodSummary) => (period.isDeleted ? ('removed' as const) : period.isActive ? null : ('muted' as const));
  protected readonly stands = lifecycleBadge;
  protected readonly date = (value: string): string => formatDate(value);

  private readonly rowActions = new WeakMap<FinancialPeriodSummary, readonly RowAction[]>();

  /** What a row of the tab offers: to look at the period, and to move it along as far as the person may. The same array for the same row. */
  protected actionsOf(period: FinancialPeriodSummary): readonly RowAction[] {
    let actions = this.rowActions.get(period);
    if (actions === undefined) {
      actions = period.isDeleted ? [VIEW_PERIOD] : [VIEW_PERIOD, ...lifecycleRowActions(period.status, PERIOD_PERMISSIONS)];
      this.rowActions.set(period, actions);
    }
    return actions;
  }

  protected async actOnPeriod(id: string, period: FinancialPeriodSummary): Promise<void> {
    if (id === 'view') {
      // The period is a record of its own, over this one, and what is done to it there shows in this table when it closes.
      await this.recordModals.open(financialPeriodModal, { mode: 'view', id: period.id }, { injector: this.injector }).result;
      void this.reloadPeriods();
      return;
    }
    await this.periodCommands.run(id as LifecycleActionId, period);
  }

  /** Reads the year again for its periods: what was done to one of them shows. */
  private async reloadPeriods(): Promise<void> {
    const year = this.record;
    if (year === null) {
      return;
    }

    try {
      this.periods.set((await firstValueFrom(this.api.get(year.id))).periods);
    } catch (error) {
      this.notifications.error(ApiError.from(error).message);
    }
  }
}
