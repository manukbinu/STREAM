import { DatePipe } from '@angular/common';
import { Component, Injector, computed, effect, inject, untracked } from '@angular/core';
import { takeUntilDestroyed, toSignal } from '@angular/core/rxjs-interop';
import { FormControl, FormGroup, ReactiveFormsModule, Validators } from '@angular/forms';
import { ActivatedRoute } from '@angular/router';
import { WorkingContextStore } from '@erp/core';
import {
  ActionButton,
  Alert,
  Button,
  Checkbox,
  DatePicker,
  DescriptionItem,
  DescriptionList,
  FormModal,
  FormSection,
  FormSpan,
  ModalService,
  NotificationService,
  PERMISSION_CHECKER,
  Select,
  StatusBadge,
  TextInput,
  addDays,
  compareDates,
  formatDate,
  injectRecordModal,
  isDateOnly,
  type FormSaveResult,
  type SelectOption,
} from '@erp/ui';
import { firstValueFrom } from 'rxjs';
import { canOpenHistory, openRecordHistory } from '../../activity-log/record-history';
import { requiredText, trimmed } from '../../data/validators';
import { saveFinancial } from '../financial-save';
import { editableFields, lifecycleActions, lifecycleBadge, type LifecycleAction } from '../lifecycle';
import { injectLifecycleCommands } from '../lifecycle-commands';
import { ADMINISTRATION_PERMISSIONS } from '../../permissions';
import { FinancialYearsApi } from '../financial-years/financial-years-api';
import { injectYearChoices, type YearChoice } from '../year-choices';
import type { FinancialPeriodDetail } from './financial-period-models';
import { FinancialPeriodsApi } from './financial-periods-api';

const CODE_PATTERN = /^[A-Za-z0-9_-]+$/;
/** A whole number from 1 to 999: a year has a handful of periods, and a person types the number. */
const SEQUENCE_PATTERN = /^[1-9]\d{0,2}$/;

const PERMISSIONS = ADMINISTRATION_PERMISSIONS.financialPeriod;

/** Why a record that cannot be changed in the status it is in cannot be, in a sentence. */
const WHY: Readonly<Record<string, string>> = {
  Open: 'An open period can only be renamed.',
  Closed: 'A closed period cannot be changed. Reopen it to make changes.',
  Locked: 'A locked period cannot be changed. Reopen it to make changes.',
};

/**
 * A financial period: opened in the record modal to add one to a year, change it or look at it (docs/adr/0015). Its year is chosen when it is added and
 * does not change after. The dates are calendar days that lie within the year's, and the end is not before the start.
 *
 * What may be changed depends on where the period stands (docs/adr/0017): everything while it is a Draft, only the name while it is Open, nothing
 * once it is Closed or Locked; a sentence says so. The record's own actions, Open, Close, Lock and Reopen, are in the footer for a person who holds
 * them: they act on the record as it was saved, so they wait while there is something typed that is not.
 *
 * Adding a period suggests where it goes: the next number in its year and the day after the last period's end, which the person can change. A year
 * whose last day is already covered has no day to suggest, so the start is left for the person.
 */
@Component({
  selector: 'erp-financial-period-form',
  imports: [ReactiveFormsModule, ActionButton, Alert, Button, Checkbox, DatePicker, DatePipe, DescriptionItem, DescriptionList, FormModal, FormSection, FormSpan, Select, StatusBadge, TextInput],
  templateUrl: './financial-period-form.html',
})
export class FinancialPeriodForm {
  private readonly api = inject(FinancialPeriodsApi);
  private readonly yearsApi = inject(FinancialYearsApi);
  private readonly permissions = inject(PERMISSION_CHECKER);
  private readonly workingContext = inject(WorkingContextStore);
  private readonly notifications = inject(NotificationService);
  private readonly modals = inject(ModalService);
  private readonly injector = inject(Injector);
  private readonly route = inject(ActivatedRoute);
  protected readonly context = injectRecordModal<FinancialPeriodDetail, FinancialPeriodDetail>();
  private readonly years = injectYearChoices();

  protected readonly creating = this.context.mode === 'create';
  protected readonly record = this.context.record;
  protected readonly busy = this.context.modal.busy;
  protected readonly dirty = this.context.modal.dirty;
  /** Save and New keeps the year and whether the period is on: the next period usually goes in the same year. */
  protected readonly keep = ['financialYearId', 'isActive'] as const;

  /** What the status lets a person change (everything in create). */
  private readonly editable = this.record === null ? 'all' : editableFields(this.record.status);
  /** Nothing is said of a save that sends nothing: a period that is Closed or Locked has nothing in it to save. */
  protected readonly successMessage = this.creating ? 'Financial period added.' : this.editable === 'none' ? undefined : 'Financial period saved.';
  protected readonly fieldsLocked = this.editable !== 'all';
  protected readonly nameLocked = this.editable === 'none';
  /** The sentence that says why something is read-only, while editing. */
  protected readonly why = this.context.mode === 'edit' && this.record !== null ? (WHY[this.record.status] ?? null) : null;

  protected readonly canEdit = computed(() => this.permissions.can(PERMISSIONS.edit) && this.editable !== 'none' && this.record?.isDeleted !== true);
  /**
   * The history of the period is read from the activity log: for a person who may read it, over a period that exists, and while there is a modal to
   * spare (a period opened from the Periods tab of its year is the second modal over the page, which cannot have another over it).
   */
  protected readonly canShowHistory = computed(() => this.record !== null && this.permissions.can(ADMINISTRATION_PERMISSIONS.activityLog.view) && canOpenHistory(this.context.modal.level));

  protected readonly form = new FormGroup({
    financialYearId: new FormControl<number | null>(null, { validators: [Validators.required] }),
    sequenceNumber: new FormControl('', { nonNullable: true, validators: [requiredText, trimmed(Validators.pattern(SEQUENCE_PATTERN))] }),
    code: new FormControl('', { nonNullable: true, validators: [requiredText, Validators.maxLength(30), trimmed(Validators.pattern(CODE_PATTERN))] }),
    name: new FormControl('', { nonNullable: true, validators: [requiredText, Validators.maxLength(200)] }),
    startDate: new FormControl<string | null>(null, { validators: [Validators.required] }),
    endDate: new FormControl<string | null>(null, { validators: [Validators.required] }),
    isActive: new FormControl(true, { nonNullable: true }),
  });

  private readonly yearId = toSignal(this.form.controls.financialYearId.valueChanges, { initialValue: this.form.controls.financialYearId.value });
  private readonly startValue = toSignal(this.form.controls.startDate.valueChanges, { initialValue: this.form.controls.startDate.value });

  /** The years a period can be in. The year of a period that is being looked at is there, even if the years could not be listed or it has been deleted. */
  private readonly yearChoices = computed<readonly YearChoice[]>(() => {
    const listed = this.years();
    const period = this.record;
    return period === null || listed.some((year) => year.id === period.financialYearId)
      ? listed
      : [...listed, { id: period.financialYearId, code: period.yearCode, name: period.yearCode, status: null, startDate: null, endDate: null }];
  });
  protected readonly yearOptions = computed<readonly SelectOption<number>[]>(() =>
    this.yearChoices().map((year) => ({ value: year.id, label: year.name, description: year.status === null ? year.code : `${year.code} · ${year.status}` })),
  );
  private readonly year = computed(() => this.yearChoices().find((candidate) => candidate.id === this.yearId()) ?? null);

  /** A period lies within its year: the dates the year has, when they are known. */
  protected readonly firstDay = computed(() => this.year()?.startDate ?? null);
  protected readonly lastDay = computed(() => this.year()?.endDate ?? null);
  /** And its end is not before its start. */
  protected readonly endMin = computed(() => {
    const start = this.startValue();
    return isDateOnly(start) ? start : this.firstDay();
  });
  protected readonly yearDates = computed(() => {
    const year = this.year();
    return year?.startDate && year.endDate ? `The year runs from ${formatDate(year.startDate)} to ${formatDate(year.endDate)}.` : undefined;
  });

  protected readonly badge = this.record === null ? null : lifecycleBadge(this.record.status);

  /** The actions of the life cycle that apply to this period, as far as the person may do them. */
  protected readonly footerActions = computed<readonly LifecycleAction[]>(() =>
    this.record === null || this.record.isDeleted ? [] : lifecycleActions(this.record.status, (code) => this.permissions.can(code), PERMISSIONS),
  );

  private readonly commands = injectLifecycleCommands({
    api: this.api,
    noun: 'period',
    // The modal closes with the period and the list that opened it hears of it, so the list and the header are told once, there.
    changed: () => undefined,
  });

  constructor() {
    const period = this.record;
    if (period !== null) {
      this.form.patchValue({
        financialYearId: period.financialYearId,
        sequenceNumber: String(period.sequenceNumber),
        code: period.code,
        name: period.name,
        startDate: period.startDate,
        endDate: period.endDate,
        isActive: period.isActive,
      });
    }

    if (this.creating) {
      // The year the list is showing, or the one the person works in, is where a new period most likely goes, once the years are known.
      effect(() => {
        const years = this.years();
        untracked(() => this.chooseFirstYear(years));
      });
      // A year that is chosen says what comes next in it.
      this.form.controls.financialYearId.valueChanges.pipe(takeUntilDestroyed()).subscribe((id) => void this.suggest(id));
    }
  }

  protected readonly save = (value: ReturnType<typeof this.form.getRawValue>): Promise<FormSaveResult<FinancialPeriodDetail>> => {
    const period = this.record;
    if (period !== null && this.editable === 'none') {
      // Nothing about it can be changed in this status: there is nothing to send, and what is shown stands.
      return Promise.resolve({ ok: true, value: period });
    }

    const body = {
      sequenceNumber: Number(value.sequenceNumber.trim()),
      code: value.code.trim(),
      name: value.name.trim(),
      startDate: value.startDate as string,
      endDate: value.endDate as string,
      isActive: value.isActive,
    };
    const call = period === null ? this.api.create({ ...body, financialYearId: value.financialYearId as number }) : this.api.update(period.id, { ...body, version: period.version });
    return saveFinancial(call, {
      fieldFor: { 'financial.sequence_taken': 'sequenceNumber' },
      onStale: () => {
        this.notifications.warning('Someone else changed this period while you were editing it, so it has been opened again as it is now. Check it and make your change again.');
        this.context.requestEdit();
      },
    });
  };

  /** A period was added and the form starts over for the next one in the same year: say what comes next. */
  protected onSaved(): void {
    void this.suggest(this.form.controls.financialYearId.value);
  }

  /** What was done to the period, from its being made to now: opened in a modal over this one. */
  protected showHistory(): void {
    const period = this.record;
    if (period !== null) {
      void openRecordHistory(this.modals, { entity: 'FinancialPeriod', recordId: String(period.id), name: period.name }, this.injector);
    }
  }

  protected async run(action: LifecycleAction): Promise<void> {
    const period = this.record;
    if (period === null) {
      return;
    }

    const outcome = await this.commands.run(action.id, { id: period.id, name: period.name });
    if (outcome.ok) {
      this.context.modal.close((outcome.record as FinancialPeriodDetail | null) ?? period);
    }
  }

  private chooseFirstYear(years: readonly YearChoice[]): void {
    const control = this.form.controls.financialYearId;
    if (control.value !== null || control.dirty) {
      return;
    }

    const asked = Number(this.route.snapshot.queryParamMap.get('year'));
    const wanted = Number.isSafeInteger(asked) && asked > 0 ? asked : (this.workingContext.year()?.id ?? null);
    if (wanted !== null && years.some((year) => year.id === wanted)) {
      control.setValue(wanted);
    }
  }

  /**
   * What comes next in a year: the number after its highest (a deleted period keeps its number), and the day after the last live period ends (or the
   * year's first day, if it has none). When that day is past the year's end there is nothing to suggest.
   */
  private async suggest(yearId: number | null): Promise<void> {
    if (yearId === null) {
      return;
    }

    try {
      const year = await firstValueFrom(this.yearsApi.get(yearId));
      const { financialYearId, sequenceNumber, startDate } = this.form.controls;
      if (financialYearId.value !== yearId) {
        return; // another year was chosen while this was on its way
      }

      const highest = year.periods.reduce((best, period) => Math.max(best, period.sequenceNumber), 0);
      const lastEnd = year.periods.reduce<string | null>((best, period) => (period.isDeleted || (best !== null && compareDates(period.endDate, best) <= 0) ? best : period.endDate), null);
      if (sequenceNumber.pristine) {
        sequenceNumber.setValue(String(highest + 1));
      }
      if (startDate.pristine) {
        const next = lastEnd === null ? year.startDate : addDays(lastEnd, 1);
        startDate.setValue(compareDates(next, year.endDate) > 0 ? null : next);
      }
    } catch {
      // A suggestion is not worth a message: the person fills the fields in themselves.
    }
  }
}
