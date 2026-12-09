import { Component, computed, input, linkedSignal, output } from '@angular/core';
import { FormsModule } from '@angular/forms';
import { RouterLink } from '@angular/router';
import { periodStatusPresentation, type ContextLevel, type ContextOption, type ContextSelection, type ContextView } from '@erp/core';
import { Button, HasPermission, Icon, Select, Skeleton, StatusBadge, type SelectOption } from '@erp/ui';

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
 *    no open period). The period lists the periods of the year that is chosen, and says where it stands with a drawing and a word: open, or
 *    closed or locked, in which work is read-only. A year that has no period to work in yet is listed and cannot be chosen.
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
  /** The periods of the year that is chosen (every period while no year is). A period that does not say its year is listed whichever year it is. */
  private readonly periodsOfYear = computed(() => {
    const { periods, selection } = this.view();
    return selection.yearId === null ? periods : periods.filter((option) => option.yearId === undefined || option.yearId === selection.yearId);
  });
  protected readonly periods = computed(() => toOptions(this.periodsOfYear()));
  /**
   * What the four selects show: what the store says, and what the person has just chosen until the store has answered. A select keeps the value
   * its person gave it, so when a choice is refused the bar must be told to put the old one back; it is, because the store gives a new view then.
   */
  protected readonly selection = linkedSignal<ContextSelection>(() => this.view().selection);
  protected readonly missingBranch = computed(() => this.view().missing?.includes('branch') ?? false);
  protected readonly missingPeriod = computed(() => this.view().missing?.includes('period') ?? false);
  /** What the one button on a phone says: where the person works (and in which period, once there is one), or that they have to choose. */
  protected readonly summary = computed(() => {
    const { companyId, branchId } = this.selection();
    const company = this.view().companies.find((option) => option.id === companyId);
    const branch = this.view().branches.find((option) => option.id === branchId);
    if (company === undefined) {
      return 'Choose where you work';
    }

    const period = this.period();
    return branch === undefined ? company.label : period === undefined ? `${company.label} · ${branch.label}` : `${company.label} · ${branch.label} · ${period.label}`;
  });

  protected readonly period = computed(() => this.view().periods.find((option) => option.id === this.selection().periodId));
  /** What the bar tells the person about the period they are working in: its status, in a drawing and a word. A Draft cannot be chosen, so it has none. */
  protected readonly periodBadge = computed(() => {
    const status = this.period()?.status;
    return status === undefined || status === 'draft' ? null : periodStatusPresentation(status);
  });
  /** There are periods, but none of them is open: new transactions have nowhere to go. */
  protected readonly noOpenPeriod = computed(() => this.periodsOfYear().length > 0 && !this.periodsOfYear().some((option) => option.status === 'open'));
  /** What the year says while none is chosen: that there is one to choose, or that the company has none. */
  protected readonly yearPlaceholder = computed(() => (this.missingPeriod() && this.years().length > 0 ? 'Choose a year' : 'No financial year'));
  /** What the period says while none is chosen: that there is one to choose, that none of the year's is open, or that there is none. */
  protected readonly periodPlaceholder = computed(() => (this.missingPeriod() ? 'Choose a period' : this.noOpenPeriod() ? 'No open period' : 'No period'));

  protected choose(level: ContextLevel, id: number | null): void {
    if (id !== null) {
      this.selection.update((current) => ({ ...current, ...(level === 'company' ? { companyId: id } : level === 'branch' ? { branchId: id } : level === 'year' ? { yearId: id } : { periodId: id }) }));
      this.selected.emit({ level, id });
    }
  }
}
