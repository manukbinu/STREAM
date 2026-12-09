import { Component, computed, inject, signal } from '@angular/core';
import { WorkingContextStore, type ContextOption, type PeriodOption } from '@erp/core';
import { Alert, Button, ModalFooter, Select, injectModal, type SelectOption } from '@erp/ui';

/** Whether the dialog changed the context (`true`) or was left (`undefined`). */
export type ContextSelectionResult = true | undefined;

const toOptions = (options: readonly ContextOption[]): readonly SelectOption<number>[] =>
  options.map(({ id, label, description, disabled }) => ({ value: id, label, description, disabled }));

/**
 * Where do you work? The dialog that asks for the company, the branch and the financial period when something is missing: a first sign-in with
 * several companies, a company whose branch is not remembered, a company with open periods and none chosen, or a remembered choice that is no
 * longer allowed (docs/adr/0016). It also serves the phone, where the four selectors of the header do not fit and one button opens this instead.
 *
 * It changes nothing until Continue: the choice is sent to the server once, which validates it, remembers it and answers with the context
 * it resolved. Leaving it ("Not now") keeps what was there; a screen that needs a company or a branch asks again.
 *
 * The financial year and period are asked for when the company has any. Choosing a year proposes a period of it, and choosing a period says its
 * year; a company that is chosen here starts from the period nearest to today. The period is the one that is asked for: it is what the server needs.
 */
@Component({
  selector: 'erp-context-selection-dialog',
  imports: [Alert, Button, ModalFooter, Select],
  template: `
    <div class="body">
      <p class="intro">{{ intro() }}</p>

      @if (failure(); as message) {
        <erp-alert tone="danger" heading="That could not be applied">{{ message }}</erp-alert>
      }

      <erp-select
        label="Company"
        placeholder="Choose a company"
        [options]="companies()"
        [value]="companyId()"
        [required]="true"
        [searchable]="companies().length > 8"
        (valueChange)="chooseCompany($event)"
      />

      <erp-select
        label="Branch"
        placeholder="Choose a branch"
        emptyText="No branch is assigned to you in this company"
        [options]="branches()"
        [value]="branchId()"
        [required]="branches().length > 0"
        [disabled]="companyId() === null || branches().length === 0"
        [loading]="loadingBranches()"
        (valueChange)="branchId.set($event)"
      />

      @if (years().length > 0) {
        <erp-select
          label="Financial year"
          placeholder="Choose a year"
          emptyText="This company has no financial year yet"
          [options]="years()"
          [value]="yearId()"
          [disabled]="companyId() === null || loadingBranches()"
          (valueChange)="chooseYear($event)"
        />

        <erp-select
          label="Financial period"
          placeholder="Choose a period"
          emptyText="This year has no periods yet"
          [options]="periodOptions()"
          [value]="periodId()"
          [required]="periodToChoose()"
          [disabled]="companyId() === null || loadingBranches() || periodOptions().length === 0"
          (valueChange)="choosePeriod($event)"
        />
      }
    </div>

    <ng-template erpModalFooter>
      <div class="footer">
        <erp-button variant="ghost" [disabled]="saving()" (action)="leave()">Not now</erp-button>
        <erp-button variant="primary" [disabled]="!complete()" [loading]="saving()" (action)="apply()">Continue</erp-button>
      </div>
    </ng-template>
  `,
  styles: `
    :host {
      display: block;
    }

    .body {
      display: grid;
      gap: var(--erp-space-4);
      min-width: 0;
    }

    .intro {
      margin: 0;
      color: var(--erp-color-text-muted);
    }

    .footer {
      display: flex;
      justify-content: flex-end;
      gap: var(--erp-space-3);
    }
  `,
})
export class ContextSelectionDialog {
  private readonly store = inject(WorkingContextStore);
  private readonly modal = injectModal<unknown, ContextSelectionResult>();

  protected readonly companies = computed(() => toOptions(this.store.view().companies));
  protected readonly companyId = signal<number | null>(this.store.selection().companyId);
  protected readonly branchId = signal<number | null>(this.store.selection().branchId);
  protected readonly yearId = signal<number | null>(this.store.selection().yearId);
  protected readonly periodId = signal<number | null>(this.store.selection().periodId);
  protected readonly branches = signal<readonly SelectOption<number>[]>(toOptions(this.store.view().branches));
  protected readonly years = signal<readonly SelectOption<number>[]>(toOptions(this.store.view().years));
  /** Every period of the company that is chosen, each with its year. */
  private readonly periods = signal<readonly PeriodOption[]>(this.store.view().periods);
  /** The period proposed for each year, by the year's id. */
  private readonly proposals = signal<Readonly<Record<number, number>>>(this.store.view().proposals ?? {});
  protected readonly loadingBranches = signal(false);
  /** The branches of the chosen company could not be had, so "no branches" would be a guess: nothing can be applied until another try. */
  private readonly branchesFailed = signal(false);
  protected readonly saving = signal(false);
  protected readonly failure = signal<string | null>(null);

  /** The periods of the year that is chosen (every period while no year is). */
  protected readonly periodOptions = computed<readonly SelectOption<number>[]>(() => {
    const year = this.yearId();
    return toOptions(this.periods().filter((period) => year === null || period.yearId === undefined || period.yearId === year));
  });
  /** There is a period to work in, so one has to be chosen: a Draft cannot be, and a company with none has nothing to ask. */
  protected readonly periodToChoose = computed(() => this.periods().some((period) => period.status !== 'draft'));

  protected readonly intro = computed(() =>
    this.years().length > 0
      ? 'Choose the company, branch and financial period you are working in. You can change them at any time from the top of the page.'
      : 'Choose the company and branch you are working in. You can change them at any time from the top of the page.',
  );

  /** A company is chosen, and a branch if the company has any to choose from, and a period if the company has any to work in. */
  protected readonly complete = computed(
    () =>
      this.companyId() !== null &&
      (this.branches().length === 0 || this.branchId() !== null) &&
      (!this.periodToChoose() || this.periodId() !== null) &&
      !this.loadingBranches() &&
      !this.branchesFailed(),
  );

  protected async chooseCompany(id: number | null): Promise<void> {
    if (id === this.companyId()) {
      return;
    }

    this.companyId.set(id);
    this.branchId.set(null);
    this.yearId.set(null);
    this.periodId.set(null);
    this.branches.set([]);
    this.years.set([]);
    this.periods.set([]);
    this.proposals.set({});
    this.failure.set(null);
    this.branchesFailed.set(false);
    if (id === null) {
      return;
    }

    this.loadingBranches.set(true);
    const result = await this.store.optionsFor(id);
    // The person may have chosen another company while this was on its way.
    if (this.companyId() !== id) {
      return;
    }

    this.loadingBranches.set(false);
    if (result.ok) {
      this.branches.set(toOptions(result.branches));
      this.years.set(toOptions(result.years));
      this.periods.set(result.periods);
      this.proposals.set(result.proposals);
      // One branch to choose from is not a choice: it is taken, and the person can still change it.
      if (result.branches.length === 1) {
        this.branchId.set(result.branches[0].id);
      }
      // A company starts from the period nearest to today, which the person can change.
      const start = result.periods.find((period) => period.id === result.proposedPeriodId);
      if (start !== undefined) {
        this.periodId.set(start.id);
        this.yearId.set(start.yearId ?? null);
      }
    } else {
      this.branchesFailed.set(true);
      this.failure.set(result.error.message);
    }
  }

  /** A year is chosen: a period of it is proposed, and the person can choose another. */
  protected chooseYear(id: number | null): void {
    this.yearId.set(id);
    this.periodId.set(id === null ? null : (this.proposals()[id] ?? null));
  }

  /** A period is chosen: it says which year it is in. */
  protected choosePeriod(id: number | null): void {
    this.periodId.set(id);
    const year = this.periods().find((period) => period.id === id)?.yearId;
    if (year !== undefined) {
      this.yearId.set(year);
    }
  }

  protected async apply(): Promise<void> {
    const companyId = this.companyId();
    if (companyId === null || !this.complete() || this.saving()) {
      return;
    }

    const periodId = this.periodId();
    this.saving.set(true);
    this.modal.setBusy(true);
    const result = await this.store.apply({ companyId, branchId: this.branchId(), ...(periodId === null ? {} : { financialPeriodId: periodId }) });
    this.modal.setBusy(false);
    this.saving.set(false);

    if (result.ok) {
      this.modal.close(true);
    } else {
      this.failure.set(result.error.message);
    }
  }

  protected leave(): void {
    void this.modal.requestClose();
  }
}
