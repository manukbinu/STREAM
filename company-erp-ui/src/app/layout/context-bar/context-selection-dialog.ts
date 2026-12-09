import { Component, computed, inject, signal } from '@angular/core';
import { WorkingContextStore, type ContextOption } from '@erp/core';
import { Alert, Button, ModalFooter, Select, injectModal, type SelectOption } from '@erp/ui';

/** Whether the dialog changed the context (`true`) or was left (`undefined`). */
export type ContextSelectionResult = true | undefined;

const toOptions = (options: readonly ContextOption[]): readonly SelectOption<number>[] =>
  options.map(({ id, label, description }) => ({ value: id, label, description }));

/**
 * Where do you work? The dialog that asks for the company and branch when something is missing: a first sign-in with several companies,
 * a company whose branch is not remembered, or a remembered choice that is no longer allowed (docs/adr/0016). It also serves the phone,
 * where the four selectors of the header do not fit and one button opens this instead.
 *
 * It changes nothing until Continue: the choice is sent to the server once, which validates it, remembers it and answers with the context
 * it resolved. Leaving it ("Not now") keeps what was there; a screen that needs a company or a branch asks again.
 */
@Component({
  selector: 'erp-context-selection-dialog',
  imports: [Alert, Button, ModalFooter, Select],
  template: `
    <div class="body">
      <p class="intro">Choose the company and branch you are working in. You can change them at any time from the top of the page.</p>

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
  protected readonly branches = signal<readonly SelectOption<number>[]>(toOptions(this.store.view().branches));
  protected readonly loadingBranches = signal(false);
  /** The branches of the chosen company could not be had, so "no branches" would be a guess: nothing can be applied until another try. */
  private readonly branchesFailed = signal(false);
  protected readonly saving = signal(false);
  protected readonly failure = signal<string | null>(null);

  /** A company is chosen, and a branch if the company has any to choose from. */
  protected readonly complete = computed(
    () => this.companyId() !== null && (this.branches().length === 0 || this.branchId() !== null) && !this.loadingBranches() && !this.branchesFailed(),
  );

  protected async chooseCompany(id: number | null): Promise<void> {
    if (id === this.companyId()) {
      return;
    }

    this.companyId.set(id);
    this.branchId.set(null);
    this.branches.set([]);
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
      // One branch to choose from is not a choice: it is taken, and the person can still change it.
      if (result.branches.length === 1) {
        this.branchId.set(result.branches[0].id);
      }
    } else {
      this.branchesFailed.set(true);
      this.failure.set(result.error.message);
    }
  }

  protected async apply(): Promise<void> {
    const companyId = this.companyId();
    if (companyId === null || !this.complete() || this.saving()) {
      return;
    }

    this.saving.set(true);
    this.modal.setBusy(true);
    const result = await this.store.apply({ companyId, branchId: this.branchId() });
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
