import { NgTemplateOutlet } from '@angular/common';
import {
  Component,
  ElementRef,
  Injector,
  TemplateRef,
  afterNextRender,
  afterRenderEffect,
  booleanAttribute,
  computed,
  effect,
  inject,
  input,
  numberAttribute,
  signal,
  untracked,
  viewChild,
} from '@angular/core';
import { takeUntilDestroyed } from '@angular/core/rxjs-interop';
import { EMPTY, Subject, catchError, concat, debounce, defer, map, of, switchMap, timer, type Observable } from 'rxjs';
import { Button } from '../../components/button/button';
import { Icon } from '../../components/icon/icon';
import type { IconName } from '../../components/icon/icons';
import { formatText } from '../../overlays/internal/format';
import { ListNavigation, type NavigableItem } from '../../overlays/internal/list-navigation';
import { normalizeText } from '../../overlays/internal/text';
import { PopoverController } from '../../overlays/popover/popover-controller';
import type { SelectOption } from '../../overlays/select/select';
import { ErpControl, type ControlSize } from '../control/erp-control';
import { FieldValue } from '../field/field-value';
import { FormField } from '../field/form-field';
import { chipsThatFit } from './chips-fit';
import { MultiSelectChip } from './multi-select-chip';
import { MultiSelectList, multiOptionId, type MultiSelectActions, type MultiSelectRow } from './multi-select-list';

/** Read-only, this many chips are drawn until the person asks for all of them: a record can hold hundreds, and a view must stay a view. */
const VIEW_CHIPS = 12;

/** `field` is the inset well of a form, with its chips; `chip` is the small raised pill of a bar of filters, which says how many. */
export type MultiSelectVariant = 'field' | 'chip';

/**
 * Asks the server for the options that go with what was typed (`''` when nothing was): the same shape as the lookup's, with the options of a select. A promise or an
 * observable; a search that is still out when a newer one starts is dropped, so an older answer never overwrites a newer one.
 */
export type MultiSelectSearch<T = unknown> = (term: string) => Observable<readonly SelectOption<T>[]> | Promise<readonly SelectOption<T>[]>;

/** What the list of a multi-select that asks the server is doing: nothing asked yet, asking, answered with something, answered with nothing, or could not be answered. */
type SearchStatus = 'idle' | 'loading' | 'ready' | 'empty' | 'error';

/** What came of a question: `options` is left out while it is being asked, so that what was shown stays until the answer is there. */
interface Answer<T> {
  readonly status: SearchStatus;
  readonly options?: readonly SelectOption<T>[];
}

/** A question for the server: wait for a pause in the typing first (typing) or ask at once (opening the list, trying again). `null` withdraws whatever is asked or about to be. */
type Question = { readonly term: string; readonly wait: boolean } | null;

/** What the template draws for a chosen value: a chosen option, or a value that no option has (kept, so that it can be seen and taken away). */
interface Chip<T> {
  readonly key: string;
  readonly value: T;
  readonly label: string;
  /** Some option has this value. */
  readonly known: boolean;
  /** It cannot be taken away: its option is disabled. */
  readonly locked: boolean;
}

/** Where the active option starts when the list opens. */
type StartAt = 'selected' | 'first' | 'last';

const whole = (fallback: number) => (value: unknown) => Math.max(0, numberAttribute(value, fallback));

/** A limit is a whole number of one or more; anything else is no limit. */
const toLimit = (value: unknown): number | undefined => {
  const limit = numberAttribute(value, Number.NaN);
  return Number.isNaN(limit) || limit < 1 ? undefined : Math.floor(limit);
};

/** A key that types a character: one that is not a command, and that is not a key with a name ("Enter", "ArrowDown"). */
const isCharacter = (event: KeyboardEvent): boolean => event.key.length === 1 && !event.ctrlKey && !event.metaKey && !event.altKey;

/**
 * A control that chooses any number of the things in a list. It is a form control on `ErpControl`: its value is an array of the values of
 * the chosen options (`formControlName`, `[formControl]`, `ngModel`, or `[(value)]` without a form).
 *
 * ```html
 * <erp-multi-select label="Roles" [options]="roles" formControlName="roleIds" />
 * <erp-multi-select variant="chip" ariaLabel="Status" icon="filter" [options]="statuses" [(value)]="status" />
 * ```
 *
 * Closed, a `field` shows what is chosen as chips in an inset well, each with a button that takes it away ("Remove Administrator"); the ones
 * that do not fit are summed up as "+N more". Open, it is the same list as `erp-select`'s with a check box in front of each option, a search
 * box when there are more than `searchThreshold` options, and the buttons "Select all" and "Clear" (every multi-select has them; `[showSelectAll]="false"` leaves them
 * out, for a list that must never be chosen whole). "Select all" chooses the options the list shows: all of them, or, with something typed in the search box, the ones it
 * found; "Clear" takes everything off that can be taken off. With `maxSelected` the options that are not chosen cannot be once the limit is reached, and "Select all" is
 * not offered when it would pass the limit.
 *
 * It follows the select-only combobox of the WAI-ARIA Authoring Practices with a multi-select listbox: the control keeps the focus; Enter,
 * Space or an arrow opens the list; the arrows, Home, End and Page Up and Down move through it; Space (or Enter) turns the active option on
 * or off and the list stays open; typing jumps to an option; Ctrl+A (with the buttons) chooses all that is shown, or none when the whole list is shown and all of it is chosen;
 * Backspace takes the last chip away (in the search box, only while it is empty); Escape closes the list and the focus returns; Tab closes
 * it and moves on, going through the two buttons first when there are any. The chips' own buttons are for the pointer and for screen
 * readers: they are not stops in the tab order, so that one field is one stop.
 *
 * The value keeps its order: the chosen options in the order of the options, and after them any value that no option has. Such a value is
 * not lost, nor hidden: it is a chip with the raw value, so that a role that has since been deleted can be seen and removed. While the
 * options are on their way (`loading`) those chips are held back, so that a person does not see raw ids flash by.
 *
 * Read-only (or in a modal that shows a record) it is the chips alone, without the buttons. `[reserve]="false"` gives up the line under
 * the control where there is nothing to say, for a control in a row of filters.
 *
 * **Asking the server.** For a list too long to hold (the 5,000 manufacturers of a company) give it `search` and the options come from the server, as the lookup's
 * do: the list is what the server answers for what is typed (opening it asks for `''`, typing asks once the person stops for `debounceMs`, a newer question
 * drops an older one), shown as it came, never filtered or put in another order here; `options` and `searchThreshold` have no effect, and the search box is always there.
 * Nobody holds the whole list, so "Select all" there is "Select all shown": it chooses the options the server answered for what is typed (at most what the server gives at
 * once), new choices at the end, and is off while the server is being asked; "Clear" takes off everything chosen, what is not in the list too. Where the server cannot answer, the list says so and ends in a row "Try again". What is chosen
 * stays chosen across searches, as the value keeps it, so the values already held are named by `chosenOptions` (their labels, which the screen has from its
 * record), and the ones the person ticks are remembered as they are ticked: the chips are drawn from those, in the order the value has, which is the order the
 * person chose in. A value that nothing names is shown as the dashed chip with the value itself, so it can be seen and taken away; it never blocks anything.
 * Without `search` the control is exactly what it was.
 */
@Component({
  selector: 'erp-multi-select',
  imports: [NgTemplateOutlet, Button, FormField, FieldValue, Icon, MultiSelectChip, MultiSelectList],
  templateUrl: './multi-select.html',
  styleUrl: './multi-select.scss',
  host: { '[attr.data-variant]': 'variant()' },
})
export class MultiSelect<T = unknown> extends ErpControl<readonly T[]> {
  private readonly injector = inject(Injector);

  /** What can be chosen. The same options as `erp-select`'s. */
  readonly options = input<readonly SelectOption<T>[]>([]);
  readonly variant = input<MultiSelectVariant>('field');
  /** What it shows while nothing is chosen. Default: the library's "Select". */
  readonly placeholder = input<string | undefined>(undefined);
  /** An icon at the start of a `chip`: the kind of thing it filters. */
  readonly icon = input<IconName | undefined>(undefined);
  /** The list has a search box when there are more options than this. `0` always has one; a large number never does. */
  readonly searchThreshold = input(8, { transform: (value: unknown) => numberAttribute(value, 8) });
  /**
   * The buttons "Select all" and "Clear" at the top of the list, and Ctrl+A. On unless left out, so that every multi-select has them; leave them out (`[showSelectAll]="false"`)
   * for a list that must never be chosen whole.
   */
  readonly showSelectAll = input(true, { transform: booleanAttribute });
  /** The most that can be chosen. Past it the options that are not chosen are switched off, and "Select all" is not offered. */
  readonly maxSelected = input<number | undefined, unknown>(undefined, { transform: toLimit });
  /** The options are on their way: the list says it is busy, and a value that has no option yet is not shown raw. */
  readonly loading = input(false, { transform: booleanAttribute });
  /** What the list says when there is nothing to choose. Default: the library's "No options". */
  readonly emptyText = input<string | undefined>(undefined);
  /** How two values are told to be the same one, for values that are objects. Default: `Object.is`. */
  readonly compareWith = input<(a: T, b: T) => boolean>(Object.is);
  /** Keeps the line under the control for a message even when there is nothing to say (the default). Leave it off for a row of filters. */
  readonly reserve = input(true, { transform: booleanAttribute });
  /** Asks the server for the options that go with what was typed: with it the control is a list too long to hold, and `options` is not used (see above). */
  readonly search = input<MultiSelectSearch<T> | undefined>(undefined);
  /** What the values already held are called, for a control that asks the server: the chips of a record's own values are drawn from these. */
  readonly chosenOptions = input<readonly SelectOption<T>[]>([]);
  /** How long the person has to stop typing before the server is asked, in milliseconds. */
  readonly debounceMs = input(250, { transform: whole(250) });

  private readonly box = viewChild<ElementRef<HTMLElement>>('box');
  private readonly trigger = viewChild<ElementRef<HTMLButtonElement>>('trigger');
  private readonly row = viewChild<ElementRef<HTMLElement>>('row');
  private readonly more = viewChild<ElementRef<HTMLElement>>('more');
  private readonly probe = viewChild<ElementRef<HTMLElement>>('probe');
  private readonly panel = viewChild.required<TemplateRef<unknown>>('panel');

  protected readonly listboxId = `${this.id}-list`;

  private readonly popover = new PopoverController({
    anchor: () => this.box()?.nativeElement as HTMLElement,
    trigger: () => this.trigger()?.nativeElement as HTMLElement,
    template: () => this.panel(),
    placement: () => 'bottom-start',
    matchWidth: () => true,
    // The list sits below a search box and two buttons, so the panel itself has no role: the list inside it is the listbox.
    role: () => null,
    label: () => undefined,
    scrolls: () => false,
    opened: () => this.onOpened(),
    closed: () => this.onClosed(),
  });

  /** Whether the list is open. */
  protected readonly open = this.popover.isOpen;

  private readonly query = signal('');
  protected readonly searchText = this.query.asReadonly();

  // --- asking the server ------------------------------------------------------------------------------------------------------

  /** The options come from the server (`search` is given), not from `options`. */
  protected readonly serverSearch = computed(() => this.search() !== undefined);
  /** What the server last answered, as it came. */
  private readonly found = signal<readonly SelectOption<T>[]>([]);
  protected readonly status = signal<SearchStatus>('idle');
  /** The options the person ticked, so that their labels are known to the chips after another search has taken them out of the list. */
  private readonly ticked = signal<readonly SelectOption<T>[]>([]);
  /** The questions to ask: those from typing wait for a pause, those from opening the list or trying again do not. */
  private readonly questions = new Subject<Question>();
  /** Where the active option starts when the next answer arrives: the one that opened the list starts where the key that opened it said. */
  private startAt: StartAt = 'selected';

  // --- what is chosen ---------------------------------------------------------------------------------------------------------

  /** Everything the value holds: the chosen options in the order of the options, then the values that no option has. */
  private readonly optionChips = computed<readonly Chip<T>[]>(() => {
    const values = this.value() ?? [];
    const options = this.options();
    const same = this.compareWith();

    const known = options.flatMap((option, index): Chip<T>[] =>
      values.some((value) => same(value, option.value))
        ? [{ key: `o${index}`, value: option.value, label: option.label, known: true, locked: option.disabled === true }]
        : [],
    );
    const unknown: Chip<T>[] = [];
    for (const value of values) {
      if (!options.some((option) => same(option.value, value)) && !unknown.some((chip) => same(chip.value, value))) {
        unknown.push({ key: `u${unknown.length}`, value, label: String(value), known: false, locked: false });
      }
    }
    return [...known, ...unknown];
  });
  /**
   * Everything the value holds, for a control that asks the server, in the order the value has (which is the order the person chose in): named by `chosenOptions`, or by
   * the option that was ticked, or, failing both, the value itself. A value listed twice is one chip.
   */
  private readonly heldChips = computed<readonly Chip<T>[]>(() => {
    const same = this.compareWith();
    const names = [...this.chosenOptions(), ...this.ticked()];
    const chips: Chip<T>[] = [];
    for (const value of this.value() ?? []) {
      if (chips.some((chip) => same(chip.value, value))) {
        continue;
      }

      const named = names.find((option) => same(option.value, value));
      chips.push({ key: `v${chips.length}`, value, label: named?.label ?? String(value), known: named !== undefined, locked: named?.disabled === true });
    }
    return chips;
  });
  /** Everything the value holds, however the options are had. */
  protected readonly chips = computed<readonly Chip<T>[]>(() => (this.serverSearch() ? this.heldChips() : this.optionChips()));
  /** What is drawn: while the options are on their way, a value without an option is not yet known to be one without. */
  protected readonly drawn = computed(() => (this.loading() ? this.chips().filter((chip) => chip.known) : this.chips()));
  protected readonly count = computed(() => this.chips().length);
  protected readonly empty = computed(() => this.count() === 0);
  /** There are values, and the options that say what they are have not come: nothing is drawn, and the control says it is loading. */
  protected readonly heldBack = computed(() => this.loading() && this.count() > 0 && this.drawn().length === 0);
  private readonly unknownValues = computed(() => this.chips().flatMap((chip) => (chip.known ? [] : [chip.value])));

  /** The limit has been reached. */
  protected readonly full = computed(() => {
    const limit = this.maxSelected();
    return limit !== undefined && this.count() >= limit;
  });

  // --- what the list shows -----------------------------------------------------------------------------------------------------

  /** A list that asks the server always has a search box: what is typed is what is asked. */
  protected readonly searchable = computed(() => this.serverSearch() || this.options().length > this.searchThreshold());
  protected readonly rows = computed<readonly MultiSelectRow<T>[]>(() => {
    const full = this.full();
    if (this.serverSearch()) {
      // As the server answered: nothing is filtered here, and nothing is put in another order.
      return this.found().map((option) => this.rowOf(option, full));
    }

    const needle = this.searchable() ? normalizeText(this.query().trim()) : '';
    return this.options()
      .filter(
        (option) =>
          needle === '' || normalizeText(option.label).includes(needle) || (option.description !== undefined && normalizeText(option.description).includes(needle)),
      )
      .map((option) => this.rowOf(option, full));
  });
  /** The search failed: the list ends in a row that asks again. */
  protected readonly retry = computed(() => this.serverSearch() && this.status() === 'error');
  /** The rows the keyboard goes through: the options, and "Try again" when the search failed. */
  private readonly navRows = computed<readonly NavigableItem[]>(() => (this.retry() ? [...this.rows(), { label: this.text.lookupRetry }] : this.rows()));
  protected readonly nav = new ListNavigation(() => this.navRows());
  protected readonly activeId = computed(() => (this.open() && this.nav.activeIndex() >= 0 ? multiOptionId(this.id, this.nav.activeIndex()) : null));

  /** What "Select all" would turn on: the options the list shows that are not chosen and can be. With a search it is the ones found; asking the server, the ones it answered. */
  private readonly addable = computed(() => this.rows().filter((row) => !row.selected && !row.disabled));
  /** The list shows every option there is: it is held, and nothing is typed in its search box. */
  private readonly whole = computed(() => !this.serverSearch() && this.query().trim() === '');
  /** Every option that can be changed is chosen. */
  private readonly everythingChosen = computed(() => this.options().every((option) => option.disabled === true || this.isChosen(option)));
  /** The two buttons at the top of the list, and which of them can be pressed. */
  protected readonly actions = computed<MultiSelectActions | null>(() => {
    if (!this.showSelectAll()) {
      return null;
    }

    const missing = this.addable().length;
    const limit = this.maxSelected();
    return {
      // A list that is waiting for something (the options, the server's answer) is not yet what it will show: nothing is chosen from it until it is.
      selectAll: !this.busy() && missing > 0 && (limit === undefined || this.count() + missing <= limit),
      clear: this.chips().some((chip) => !chip.locked),
    };
  });

  /** The list is waiting for something: the options are on their way, or the server has not answered yet. */
  protected readonly busy = computed(() => this.loading() || (this.serverSearch() && this.status() === 'loading'));
  protected readonly emptyMessage = computed(() => {
    if (this.serverSearch()) {
      // What was typed found nothing; or nothing was typed and there is nothing to find, which the screen may say in its own words.
      return this.query().trim() === '' ? (this.emptyText() ?? this.text.noOptions) : this.text.multiSelectSearchNothing;
    }
    return this.options().length > 0 && this.rows().length === 0 ? this.text.noMatches : (this.emptyText() ?? this.text.noOptions);
  });
  /** What the list says under its options: that it is busy, that the search failed, that there is nothing in it, or that no more can be chosen. */
  protected readonly statusText = computed(() => {
    if (this.busy()) {
      return this.text.loading;
    }
    if (this.retry()) {
      return this.text.lookupError;
    }
    if (this.rows().length === 0) {
      // A list that asks the server has nothing to say about itself until it has been answered.
      return this.serverSearch() && this.status() !== 'empty' ? '' : this.emptyMessage();
    }
    return this.full() ? formatText(this.text.multiSelectMax, { count: this.maxSelected() ?? 0 }) : '';
  });
  /** What a screen reader is told when the results are in. */
  protected readonly announcement = computed(() => {
    if (!this.serverSearch() || this.status() !== 'ready') {
      return '';
    }
    const count = this.rows().length;
    return count === 1 ? this.text.lookupOneResult : formatText(this.text.lookupResults, { count });
  });

  // --- what the control shows --------------------------------------------------------------------------------------------------

  protected readonly shownSize = computed<ControlSize>(() => (this.variant() === 'chip' ? 'sm' : this.size()));
  protected readonly shownPlaceholder = computed(() => this.placeholder() ?? this.text.selectPlaceholder);
  /** The control's words: the placeholder, how many are chosen, and for a pill with one chosen, which. A `field` draws the words only for a screen reader once it has chips. */
  protected readonly summary = computed(() => {
    const chips = this.chips();
    if (this.heldBack()) {
      return this.text.loading;
    }
    if (chips.length === 0) {
      return this.shownPlaceholder();
    }
    return this.variant() === 'chip' && chips.length === 1 ? chips[0].label : formatText(this.text.multiSelectCount, { count: chips.length });
  });
  protected readonly interactive = computed(() => !this.isDisabled() && !this.isReadonly());
  /** The accessible name when there is no visible label to point at. A pill's name says what is chosen too. */
  protected readonly accessibleName = computed(() => {
    if (this.variant() === 'chip') {
      const name = this.ariaLabel();
      return name ? `${name}: ${this.summary()}` : null;
    }
    return this.label() ? null : (this.ariaLabel() ?? null);
  });
  protected readonly labelledBy = computed(() => (this.variant() === 'field' && this.label() ? this.labelId : null));
  /** The name of the list, which is the name of the control. */
  protected readonly listName = computed(() => this.ariaLabel() ?? (this.label() ? null : this.shownPlaceholder()));

  // --- read-only, when there are very many --------------------------------------------------------------------------------------

  /** The person asked for all of them. */
  protected readonly expanded = signal(false);
  /** One over the limit is still drawn, so that nothing is ever folded away just to hide one. */
  protected readonly foldable = computed(() => this.drawn().length > VIEW_CHIPS + 1);
  protected readonly viewed = computed(() => (this.foldable() && !this.expanded() ? this.drawn().slice(0, VIEW_CHIPS) : this.drawn()));
  protected readonly foldText = computed(() => (this.expanded() ? this.text.multiSelectShowFewer : formatText(this.text.multiSelectShowAll, { count: this.drawn().length })));

  // --- how many chips fit ------------------------------------------------------------------------------------------------------

  /** How many chips are shown; `null` is all of them (nothing has been measured, or everything fits). */
  private readonly fitting = signal<number | null>(null);
  protected readonly shown = computed(() => Math.min(this.fitting() ?? this.drawn().length, this.drawn().length));
  protected readonly hidden = computed(() => this.drawn().length - this.shown());
  protected readonly moreText = computed(() => formatText(this.text.multiSelectMore, { count: this.hidden() }));
  /** The text the mark is measured with: the widest it can be (every chip but none shown). */
  protected readonly moreProbe = computed(() => formatText(this.text.multiSelectMore, { count: this.drawn().length }));
  /** The chips whose words are cut off, which are the ones that need a tooltip. */
  private readonly cut = signal<ReadonlySet<string>>(new Set());

  /** Space was handled on its way down, so its release must not press the button as well. */
  private spaceHandled = false;

  constructor() {
    super();

    // Options that arrive or go while the list is open: the active one may no longer be there.
    effect(() => {
      this.rows();
      untracked(() => {
        if (this.open() && !this.nav.isEnabled(this.nav.activeIndex())) {
          this.activate('selected');
        }
      });
    });

    // What the server is asked (a control that asks it): a pause in the typing first, and a newer question withdraws the older one, answered or not.
    this.questions
      .pipe(
        debounce((question) => (question !== null && question.wait ? timer(this.debounceMs()) : of(0))),
        switchMap((question) => (question === null ? EMPTY : this.ask(question.term))),
        takeUntilDestroyed(),
      )
      .subscribe((answer) => this.answered(answer));

    // The active option is kept in view as the arrows move it.
    afterRenderEffect({
      write: () => {
        const index = this.nav.activeIndex();
        if (this.open() && index >= 0) {
          this.popover.panelElement?.querySelector(`[id="${multiOptionId(this.id, index)}"]`)?.scrollIntoView?.({ block: 'nearest' });
        }
      },
    });

    // What fits, once the chips are drawn, and again whenever their number or the room changes.
    afterRenderEffect({
      read: () => {
        this.drawn();
        this.variant();
        this.measure();
      },
    });
    effect((onCleanup) => {
      const row = this.row()?.nativeElement;
      if (row === undefined || typeof ResizeObserver === 'undefined') {
        return;
      }

      const observer = new ResizeObserver(() => this.measure());
      observer.observe(row);
      onCleanup(() => observer.disconnect());
    });
  }

  // --- what the template calls ------------------------------------------------------------------------------------------------

  protected removeLabel(chip: Chip<T>): string {
    return formatText(this.text.multiSelectRemove, { label: chip.label });
  }

  protected isCut(chip: Chip<T>): boolean {
    return this.cut().has(chip.key);
  }

  /** A press anywhere on the control, the chips' words included, opens or closes the list; the chips' own buttons are not part of it. */
  protected onControlClick(event: MouseEvent): void {
    if (!this.interactive() || (event.target as Element | null)?.closest('.remove')) {
      return;
    }

    // A press on the button would give it the focus; a press on a chip or on the well beside it must do the same, or the keys would have
    // nowhere to go.
    this.trigger()?.nativeElement.focus({ preventScroll: true });
    if (this.open()) {
      this.popover.close('toggle');
    } else {
      this.show('selected');
    }
  }

  protected onTriggerBlur(): void {
    // The focus goes to the search box (or a button) while the list is open; that is not leaving the control.
    if (!this.open()) {
      this.touch();
    }
  }

  protected onTriggerKeydown(event: KeyboardEvent): void {
    if (!this.interactive()) {
      return;
    }

    if (this.open()) {
      this.onOpenKeydown(event, 'trigger');
    } else {
      this.onClosedKeydown(event);
    }
  }

  /** Space presses a button when it is released. Having used it when it went down, its release must not press the button again. */
  protected onTriggerKeyup(event: KeyboardEvent): void {
    if (event.key === ' ' && this.spaceHandled) {
      this.spaceHandled = false;
      event.preventDefault();
    }
  }

  protected onSearchKeydown(event: KeyboardEvent): void {
    this.onOpenKeydown(event, 'search');
  }

  protected onSearch(text: string): void {
    this.setQuery(text);
  }

  /** "Try again": the same question, at once. */
  protected tryAgain(): void {
    this.questions.next({ term: this.query(), wait: false });
  }

  protected toggle(option: SelectOption<T>): void {
    if (!this.interactive() || option.disabled) {
      return;
    }

    const chosen = this.isChosen(option);
    if (!chosen && this.full()) {
      return;
    }

    if (this.serverSearch()) {
      this.toggleFound(option, chosen);
      return;
    }
    this.apply((candidate) => (candidate === option ? !chosen : this.isChosen(candidate)));
  }

  /** Chooses every option the list shows that can be chosen, and goes on holding what is chosen already. */
  protected selectAll(): void {
    if (!this.interactive() || this.actions()?.selectAll !== true) {
      return;
    }

    const fromButton = this.focusIsOnActions();
    const add = this.addable().map((row) => row.option);
    if (this.serverSearch()) {
      this.chooseFound(add);
    } else {
      this.apply((option) => this.isChosen(option) || add.includes(option));
    }
    this.keepFocus(fromButton);
  }

  protected clear(): void {
    if (!this.interactive()) {
      return;
    }

    const fromButton = this.focusIsOnActions();
    if (this.serverSearch()) {
      // Everything that is chosen, whether or not the list shows it now, except what cannot be changed.
      const same = this.compareWith();
      const locked = this.chips().filter((chip) => chip.locked);
      const current = this.value() ?? [];
      const kept = current.filter((value) => locked.some((chip) => same(chip.value, value)));
      if (kept.length !== current.length) {
        this.commit(kept);
      }
    } else {
      // What cannot be changed stays (an option that is switched off); everything else, what no option has included, goes.
      this.apply((option) => option.disabled === true && this.isChosen(option), () => false);
    }
    this.keepFocus(fromButton);
  }

  /** Tab went out of the two buttons: past the last it moves on from the control; before the first it goes back to where it came from. */
  protected onActionsLeft(direction: 'next' | 'previous'): void {
    if (direction === 'next') {
      this.popover.close('tab', { restoreFocus: true });
    } else {
      (this.popover.panelElement?.querySelector<HTMLElement>('input') ?? this.trigger()?.nativeElement)?.focus();
    }
  }

  // --- keyboard ---------------------------------------------------------------------------------------------------------------

  private onClosedKeydown(event: KeyboardEvent): void {
    if (event.ctrlKey || event.metaKey || (event.altKey && event.key !== 'ArrowDown')) {
      return;
    }

    switch (event.key) {
      case ' ':
        this.spaceHandled = true;
        event.preventDefault();
        this.show('selected');
        return;
      case 'Enter':
      case 'ArrowDown':
      case 'ArrowUp':
        event.preventDefault();
        this.show('selected');
        return;
      case 'Home':
        event.preventDefault();
        this.show('first');
        return;
      case 'End':
        event.preventDefault();
        this.show('last');
        return;
      case 'Backspace':
        event.preventDefault();
        this.removeLast();
        return;
    }

    if (isCharacter(event)) {
      event.preventDefault();
      if (this.searchable()) {
        // Typing starts a search: the character is the first letter of it.
        this.show('first', event.key);
      } else {
        this.show('first');
        this.nav.typeahead(event.key);
      }
    }
  }

  private onOpenKeydown(event: KeyboardEvent, from: 'trigger' | 'search'): void {
    // Ctrl+A chooses everything, or nothing when everything is chosen, as the listbox pattern says. In the search box it selects the text.
    if ((event.ctrlKey || event.metaKey) && event.key.toLowerCase() === 'a') {
      if (from === 'trigger' && this.showSelectAll()) {
        event.preventDefault();
        this.toggleAll();
      }
      return;
    }
    if (event.ctrlKey || event.metaKey || (event.altKey && event.key !== 'ArrowUp')) {
      return;
    }

    switch (event.key) {
      case 'Tab':
        // Forwards, the two buttons come first; past them (or with none) the list closes and Tab goes on from the control: the focus goes
        // back to it first, so that Tab does not go on from a list that is far away in the page.
        if (!event.shiftKey && this.focusActions()) {
          event.preventDefault();
          return;
        }
        this.popover.close('tab', { restoreFocus: true });
        return;
      case 'Enter':
        event.preventDefault();
        this.toggleActive();
        return;
      case ' ':
        // In the search box, and in the middle of a word typed on the control, a space is a character.
        if (from === 'trigger' && !this.nav.typing) {
          event.preventDefault();
          this.spaceHandled = true;
          this.toggleActive();
          return;
        }
        break;
      case 'ArrowUp':
        if (event.altKey) {
          event.preventDefault();
          this.popover.close('select');
          return;
        }
        break;
      case 'Backspace':
        // The last chip goes, as in any field of chips, but only when there is no text to take a letter from.
        if (from === 'trigger' || this.query() === '') {
          event.preventDefault();
          this.removeLast();
        }
        return;
    }

    if (this.nav.handleKey(event, { homeEnd: from === 'trigger' })) {
      event.preventDefault();
    } else if (from === 'trigger' && isCharacter(event)) {
      event.preventDefault();
      if (this.searchable()) {
        // The search box takes the focus in a moment; what is typed before it does is the start of the search, not a jump to an option.
        this.setQuery(this.query() + event.key);
      } else {
        this.nav.typeahead(event.key);
      }
    }
  }

  // --- opening and closing ----------------------------------------------------------------------------------------------------

  private show(startAt: StartAt, typed = ''): void {
    if (!this.interactive() || this.open()) {
      return;
    }

    this.query.set(this.searchable() ? typed : '');
    if (this.popover.open()) {
      if (this.serverSearch()) {
        // What the last time left in the list is not what this time asked for. The list is what the server answers, and the active option starts when it has.
        this.found.set([]);
        this.status.set('loading');
        this.startAt = startAt;
        this.questions.next({ term: this.query(), wait: false });
      }
      this.activate(startAt);
    }
  }

  /** Makes an option active: the first one chosen, or the first or last that can be changed. */
  private activate(startAt: StartAt): void {
    if (startAt === 'last') {
      this.nav.last();
      return;
    }

    if (startAt === 'selected') {
      const index = this.rows().findIndex((row) => row.selected && !row.disabled);
      if (index >= 0 && this.nav.set(index)) {
        return;
      }
    }
    this.nav.first();
  }

  private onOpened(): void {
    if (!this.searchable()) {
      return;
    }

    // The search box is drawn in the list's panel, which appears in a moment.
    afterNextRender(
      () => {
        const input = this.popover.panelElement?.querySelector<HTMLInputElement>('input');
        input?.focus();
        input?.setSelectionRange(input.value.length, input.value.length);
      },
      { injector: this.injector },
    );
  }

  private onClosed(): void {
    this.query.set('');
    this.nav.clear();
    if (this.serverSearch()) {
      // Nothing that was asked is wanted any more, and the next time the list opens it asks again.
      this.questions.next(null);
      this.found.set([]);
      this.status.set('idle');
    }
    this.touch();
  }

  /** The first of the two buttons that can be pressed gets the focus; false when there are none, or neither can. */
  private focusActions(): boolean {
    const button = this.popover.panelElement?.querySelector<HTMLButtonElement>('.actions button:not([disabled])');
    button?.focus();
    return button !== null && button !== undefined;
  }

  private toggleActive(): void {
    const index = this.nav.activeIndex();
    const row = this.rows()[index];
    if (row) {
      this.toggle(row.option);
    } else if (index >= 0 && this.retry()) {
      this.tryAgain();
    }
  }

  // --- asking the server ------------------------------------------------------------------------------------------------------

  /** What is typed changes what is asked (a control that asks the server) or what is shown (one that holds its options), and the active option starts again at the top. */
  private setQuery(text: string): void {
    this.query.set(text);
    if (this.serverSearch()) {
      this.questions.next({ term: text, wait: true });
    } else {
      this.nav.first();
    }
  }

  /** What the list says to a term: that it is being asked, and what came of it. An expected failure is a state of the list, with a way to try again; it is not an exception. */
  private ask(term: string): Observable<Answer<T>> {
    return concat(
      of<Answer<T>>({ status: 'loading' }),
      defer(() => this.search()?.(term) ?? of<readonly SelectOption<T>[]>([])).pipe(
        map((options): Answer<T> => ({ status: options.length > 0 ? 'ready' : 'empty', options })),
        catchError(() => of<Answer<T>>({ status: 'error', options: [] })),
      ),
    );
  }

  /** The server answered, or is being asked: what is in the list changes only with an answer. */
  private answered(answer: Answer<T>): void {
    this.status.set(answer.status);
    if (answer.options === undefined) {
      return;
    }

    this.found.set(answer.options);
    // A new list: the active option starts again. For the answer to the question that opened the list it is where the key that opened it said; after that, at the top.
    if (this.open()) {
      this.activate(this.startAt);
    }
    this.startAt = 'first';
  }

  // --- changing the value -----------------------------------------------------------------------------------------------------

  private isChosen(option: SelectOption<T>): boolean {
    const same = this.compareWith();
    return (this.value() ?? []).some((value) => same(value, option.value));
  }

  /** A row of the list: the option, and whether it is chosen and whether it can be changed. */
  private rowOf(option: SelectOption<T>, full: boolean): MultiSelectRow<T> {
    const selected = this.isChosen(option);
    return { option, label: option.label, selected, disabled: option.disabled === true || (full && !selected) };
  }

  /**
   * A control that asks the server turns an option on or off in the value, which keeps the order it was chosen in: a new choice goes at the end. An option that is turned
   * on is remembered, so that its chip can say what it is when another search has taken it out of the list.
   */
  private toggleFound(option: SelectOption<T>, chosen: boolean): void {
    const same = this.compareWith();
    const current = this.value() ?? [];
    if (chosen) {
      this.commit(current.filter((value) => !same(value, option.value)));
      return;
    }

    this.ticked.update((ticked) => [...ticked.filter((each) => !same(each.value, option.value)), option]);
    this.commit([...current, option.value]);
  }

  /** "Select all shown" of a control that asks the server: the options the list shows go to the end of the value, in the order shown, and are remembered like any that is ticked. */
  private chooseFound(add: readonly SelectOption<T>[]): void {
    const same = this.compareWith();
    const current = this.value() ?? [];
    const fresh = add.filter((option, index) => !current.some((value) => same(value, option.value)) && add.findIndex((other) => same(other.value, option.value)) === index);
    if (fresh.length === 0) {
      return;
    }

    this.ticked.update((ticked) => [...ticked.filter((each) => !fresh.some((option) => same(option.value, each.value))), ...fresh]);
    this.commit([...current, ...fresh.map((option) => option.value)]);
  }

  /**
   * Makes the options for which `chosen` is true the chosen ones, and keeps the values that no option has for which `keep` is true. The value
   * is always in the order of the options, those values after them, and it is only told to the form when it is not the list it already was.
   */
  private apply(chosen: (option: SelectOption<T>) => boolean, keep: (value: T) => boolean = () => true): void {
    const next = [...this.options().filter(chosen).map((option) => option.value), ...this.unknownValues().filter(keep)];
    const current = this.value() ?? [];
    if (next.length === current.length && next.every((value, index) => Object.is(value, current[index]))) {
      return;
    }
    this.commit(next);
  }

  protected remove(chip: Chip<T>): void {
    if (!this.interactive() || chip.locked) {
      return;
    }

    const same = this.compareWith();
    if (this.serverSearch()) {
      this.commit((this.value() ?? []).filter((value) => !same(value, chip.value)));
      return;
    }

    this.apply(
      (option) => this.isChosen(option) && !same(option.value, chip.value),
      (value) => !same(value, chip.value),
    );
  }

  private removeLast(): void {
    const chip = this.chips()
      .filter((candidate) => !candidate.locked)
      .at(-1);
    if (chip) {
      this.remove(chip);
    }
  }

  /**
   * Ctrl+A: everything the list shows, or nothing when the list is whole and everything in it is chosen. A part of the list (a search, the server's answer) is never turned off
   * again by it, because what it would clear is not all in sight; and a list that cannot be chosen whole (the limit) leaves what is chosen as it is.
   */
  private toggleAll(): void {
    if (this.actions()?.selectAll) {
      this.selectAll();
    } else if (this.whole() && this.everythingChosen()) {
      this.clear();
    }
  }

  /** The focus is on one of the two buttons: it was pressed with the keyboard. (A press with the pointer leaves the focus where it was.) */
  private focusIsOnActions(): boolean {
    return this.popover.panelElement?.querySelector('.actions')?.contains(document.activeElement) ?? false;
  }

  /**
   * A button that has just done its work may be off now (everything is chosen; nothing is left to clear), and one that is off cannot hold the focus. The focus goes back to
   * where the keys are, the search box or the control, instead of being lost with the button.
   */
  private keepFocus(fromButton: boolean): void {
    if (!fromButton) {
      return;
    }

    afterNextRender(
      () => {
        const held = document.activeElement;
        if (held instanceof HTMLButtonElement && !held.disabled && this.popover.panelElement?.contains(held)) {
          return;
        }
        (this.popover.panelElement?.querySelector<HTMLElement>('input') ?? this.trigger()?.nativeElement)?.focus();
      },
      { injector: this.injector },
    );
  }

  // --- layout -----------------------------------------------------------------------------------------------------------------

  /**
   * Reads how wide the chips are and how much room there is, and says how many are shown and which words are cut. The chips that are not
   * shown stay in the row, hidden but still taking their place, so that they can be measured again when the room changes.
   */
  private measure(): void {
    const row = this.row()?.nativeElement;
    const probe = this.probe()?.nativeElement;
    if (row === undefined || probe === undefined) {
      return;
    }

    const chips = [...row.querySelectorAll<HTMLElement>('.chip')];
    if (row.clientWidth <= 0 || chips.length === 0) {
      // Nothing is laid out (a control that is not on screen yet): show everything until there is something to go by.
      this.fitting.set(null);
      this.cut.set(new Set());
      return;
    }

    // The mark, when it is there, takes its room from the row: the room the chips have to share is what the row has with it, and what the
    // mark takes. Measured so, the answer is the same whether or not the mark is showing, which is what keeps it from flickering.
    const gap = Number.parseFloat(getComputedStyle(row).columnGap) || 0;
    const mark = this.more()?.nativeElement;
    const room = row.clientWidth + (mark === undefined ? 0 : mark.offsetWidth + gap);
    const fit = chipsThatFit(
      chips.map((chip) => chip.offsetWidth),
      room,
      gap,
      probe.offsetWidth,
    );
    this.fitting.set(fit >= chips.length ? null : fit);

    const cut = chips.flatMap((chip) => {
      const label = chip.querySelector<HTMLElement>('.label');
      return label !== null && label.scrollWidth > label.clientWidth + 1 ? [chip.dataset['key'] ?? ''] : [];
    });
    this.cut.set(new Set(cut));
  }
}
