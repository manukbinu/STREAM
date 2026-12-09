import { Component, computed, input, linkedSignal, output } from '@angular/core';
import { FormsModule } from '@angular/forms';
import { RouterLink } from '@angular/router';
import type { ContextLevel, ContextOption, ContextSelection, ContextView, PeriodStatus } from '@erp/core';
import { Button, HasPermission, Icon, Select, Skeleton, StatusBadge, type SelectOption, type StatusTone } from '@erp/ui';

/** What the bar tells the person about the period they are working in; a draft period cannot be chosen, so it has none. */
const PERIOD_BADGES: Readonly<Record<PeriodStatus, { readonly label: string; readonly tone: StatusTone } | null>> = {
  draft: null,
  open: { label: 'Open', tone: 'success' },
  closed: { label: 'Closed', tone: 'warning' },
  locked: { label: 'Locked', tone: 'warning' },
};

const toOptions = (options: readonly ContextOption[]): readonly SelectOption<number>[] =>
  options.map(({ id, label, description, disabled }) => ({ value: id, label, description, disabled }));

/**
 * The working context in the header (docs/adr/0016): the company, the branch, the financial year and the financial period the person
 * is working in, chosen with four compact selects. It draws what it is given and says what the person chose; the store that owns
 * the lists and the selection is `WorkingContextStore`, which for now has no companies to offer.
 *
 * Every state is drawn, because each one happens:
 *  - loading: four placeholders, and the region says it is busy;
 *  - error: what went wrong, and a way to try again;
 *  - empty: there is no company the person may work in yet;
 *  - ready: the four selects. A level with nothing to choose says why instead of staying blank (no branch assigned, no financial year,
 *    no open period), and the period shows whether it is open: work in a closed or locked period is read-only.
 * It can be used by the keyboard alone: each select opens with Enter, Space or the arrow keys.
 */
@Component({
  selector: 'erp-context-bar',
  imports: [FormsModule, RouterLink, Button, HasPermission, Icon, Select, Skeleton, StatusBadge],
  templateUrl: './context-bar.html',
  styleUrl: './context-bar.scss',
})
export class ContextBar {
  readonly view = input.required<ContextView>();

  /** The person chose `id` at `level`. */
  readonly selected = output<{ readonly level: ContextLevel; readonly id: number }>();
  /** The person asked to load the lists again. */
  readonly retried = output<void>();
  /** The person pressed the one button that stands for the four selects on a phone: the shell opens the dialog that asks. */
  readonly opened = output<void>();

  /** The permission that makes "Add a company" worth offering to someone who has no company yet. */
  protected readonly addCompanyPermission = 'administration.basic.companies.company.create';

  protected readonly companies = computed(() => toOptions(this.view().companies));
  protected readonly branches = computed(() => toOptions(this.view().branches));
  protected readonly years = computed(() => toOptions(this.view().years));
  protected readonly periods = computed(() => toOptions(this.view().periods));
  /**
   * What the four selects show: what the store says, and what the person has just chosen until the store has answered. A select keeps the value
   * its person gave it, so when a choice is refused the bar must be told to put the old one back; it is, because the store gives a new view then.
   */
  protected readonly selection = linkedSignal<ContextSelection>(() => this.view().selection);
  protected readonly missingBranch = computed(() => this.view().missing?.includes('branch') ?? false);
  /** What the one button on a phone says: where the person works, or that they have to choose. */
  protected readonly summary = computed(() => {
    const { companyId, branchId } = this.selection();
    const company = this.view().companies.find((option) => option.id === companyId);
    const branch = this.view().branches.find((option) => option.id === branchId);
    return company === undefined ? 'Choose where you work' : branch === undefined ? company.label : `${company.label} · ${branch.label}`;
  });

  protected readonly period = computed(() => this.view().periods.find((option) => option.id === this.selection().periodId));
  protected readonly periodBadge = computed(() => {
    const status = this.period()?.status;
    return status ? PERIOD_BADGES[status] : null;
  });
  /** There are periods, but none of them is open: new transactions have nowhere to go. */
  protected readonly noOpenPeriod = computed(() => this.view().periods.length > 0 && !this.view().periods.some((option) => option.status === 'open'));

  protected choose(level: ContextLevel, id: number | null): void {
    if (id !== null) {
      this.selection.update((current) => ({ ...current, ...(level === 'company' ? { companyId: id } : level === 'branch' ? { branchId: id } : level === 'year' ? { yearId: id } : { periodId: id }) }));
      this.selected.emit({ level, id });
    }
  }
}
