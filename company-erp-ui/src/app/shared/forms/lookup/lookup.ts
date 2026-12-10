import {
  Component,
  DestroyRef,
  ElementRef,
  TemplateRef,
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
import { Subject, Subscription, catchError, concat, debounce, defaultIfEmpty, defer, map, of, switchMap, take, timer, type Observable } from 'rxjs';
import { IconButton } from '../../components/button/icon-button';
import { Icon } from '../../components/icon/icon';
import type { IconName } from '../../components/icon/icons';
import { formatText } from '../../overlays/internal/format';
import { ListNavigation } from '../../overlays/internal/list-navigation';
import { PopoverController } from '../../overlays/popover/popover-controller';
import { ErpControl } from '../control/erp-control';
import { FieldValue } from '../field/field-value';
import { FormField } from '../field/form-field';
import { LookupList, lookupOptionId } from './lookup-list';

/** What a lookup offers: the `value` the control holds when it is chosen, and the `label` the person reads. */
export interface LookupOption<T = unknown> {
  readonly value: T;
  readonly label: string;
  /** A second, quieter line under the label. */
  readonly description?: string;
}

/** What it does for the list: nothing asked yet, asking, answered with something, answered with nothing, or could not be answered. */
export type LookupStatus = 'idle' | 'loading' | 'ready' | 'empty' | 'error';

/** Asks the server for the options that go with what was typed. A promise or an observable: a newer question makes the answer to an older one count for nothing. */
export type LookupSearch<T = unknown> = (term: string) => Observable<readonly LookupOption<T>[]> | Promise<readonly LookupOption<T>[]>;

/** Asks for the option of a value the control already holds, so that its label can be shown without a search. `null` says there is none. */
export type LookupResolve<T = unknown> = (value: T) => Observable<LookupOption<T> | null> | Promise<LookupOption<T> | null>;

interface Answer<T> {
  readonly status: LookupStatus;
  readonly options: readonly LookupOption<T>[];
}

const whole = (fallback: number) => (value: unknown) => Math.max(0, numberAttribute(value, fallback));

/**
 * A control that chooses one thing from a list too long to hold, so it asks the server: the person types, and the options that match are
 * shown. It is a form control on `ErpControl` (`formControlName`, `[formControl]`, `ngModel`, or `[(value)]`); its value is the `value` of
 * the option that was chosen, and `null` when none is.
 *
 * ```html
 * <erp-lookup label="Supplier" [search]="findSuppliers" [resolve]="supplierById" formControlName="supplierId" />
 * ```
 *
 * `search` is called with what was typed, once the person has stopped for `debounceMs`, and answers with an observable or a promise of the
 * options. A search that is still out when a new one starts is dropped: its answer is never shown, so an older answer cannot overwrite a
 * newer one. `minChars` holds the first search back until there are that many letters (the list says so meanwhile). Opening the list by
 * the arrow or a click searches at once, for what is typed, or for nothing at all when no one has typed: a lookup with `minChars` of 0
 * shows what the server offers first.
 *
 * `resolve` is for a value that is already there (a record that is being edited): it gives the option, so that the label can be shown
 * without a search. Without it, or when it finds nothing or fails, the value itself is shown, so a person is never left looking at an
 * empty field that is not.
 *
 * The list says what it is doing: "Type to search", a spinner, "No results", or that the search failed, with a row to try it again that the
 * keyboard reaches like any other (arrows and Enter). A screen reader is told how many results there are.
 *
 * It follows the editable combobox with a list of the WAI-ARIA Authoring Practices: the input keeps the focus, and the arrows move through
 * the list (the first result is the active one when they arrive, so typing and Enter is enough), Enter chooses (and never submits the form
 * while the list is open), Escape closes the list and puts back the label of what was chosen, Tab leaves, and keeps an option only when it
 * was moved to with the arrows. What was typed and not chosen is never kept: the label comes back when the person leaves. Emptying the field
 * empties the control.
 */
@Component({
  selector: 'erp-lookup',
  imports: [FormField, FieldValue, Icon, IconButton, LookupList],
  templateUrl: './lookup.html',
  styleUrl: './lookup.scss',
})
export class Lookup<T = unknown> extends ErpControl<T> {
  private readonly destroyed = inject(DestroyRef);

  /** Asks for the options that match what was typed. */
  readonly search = input.required<LookupSearch<T>>();
  /** Gives the option of a value that is already held, to show its label. */
  readonly resolve = input<LookupResolve<T> | undefined>(undefined);
  /** How many letters must be typed before anything is asked. */
  readonly minChars = input(0, { transform: whole(0) });
  /** How long the person has to stop typing before the question is asked, in milliseconds. */
  readonly debounceMs = input(250, { transform: whole(250) });
  /** What it shows while it is empty. Default: the library's "Search". */
  readonly placeholder = input<string | undefined>(undefined);
  /** An icon at the start of the field, such as `building`: what is looked up. */
  readonly icon = input<IconName | undefined>(undefined);
  /** Adds a button that empties the control (by default it has one). */
  readonly clearable = input(true, { transform: booleanAttribute });
  /** How two values are told to be the same one, for values that are objects. Default: `Object.is`. */
  readonly compareWith = input<(a: T, b: T) => boolean>(Object.is);
  /** Keeps the line under the control for a message even when there is nothing to say (the default). Leave it off for a row of filters. */
  readonly reserve = input(true, { transform: booleanAttribute });

  private readonly field = viewChild<ElementRef<HTMLInputElement>>('field');
  private readonly well = viewChild<ElementRef<HTMLElement>>('well');
  private readonly panel = viewChild.required<TemplateRef<unknown>>('panel');

  protected readonly listboxId = `${this.id}-list`;

  private readonly popover = new PopoverController({
    anchor: () => this.well()?.nativeElement as HTMLElement,
    trigger: () => this.field()?.nativeElement as HTMLElement,
    template: () => this.panel(),
    placement: () => 'bottom-start',
    matchWidth: () => true,
    // The list is the one thing in the panel, so it brings its own role.
    role: () => null,
    label: () => undefined,
    scrolls: () => false,
    opened: () => undefined,
    closed: () => this.onClosed(),
  });

  /** Whether the list is open. */
  protected readonly open = this.popover.isOpen;

  /** What the input shows. */
  private readonly typed = signal('');
  protected readonly shown = this.typed.asReadonly();
  /** The option the control holds, once it is known (it was chosen, or `resolve` found it). */
  private readonly chosen = signal<LookupOption<T> | null>(null);
  /** The person has changed the words, and has not chosen yet. */
  private editing = false;
  /** An option was moved to with the keyboard since the list opened: Tab keeps it, as it does in a native select. */
  private navigated = false;

  protected readonly results = signal<readonly LookupOption<T>[]>([]);
  protected readonly status = signal<LookupStatus>('idle');
  /** The value is being turned into a label. */
  protected readonly resolving = signal(false);
  private lastTerm = '';

  /** The rows the keyboard goes through: the results, and "Try again" when the search failed. */
  private readonly rows = computed(() => [
    ...this.results().map((option) => ({ label: option.label })),
    ...(this.status() === 'error' ? [{ label: this.text.lookupRetry }] : []),
  ]);
  protected readonly nav = new ListNavigation(() => this.rows());
  protected readonly activeId = computed(() => (this.open() && this.nav.activeIndex() >= 0 ? lookupOptionId(this.id, this.nav.activeIndex()) : null));

  protected readonly interactive = computed(() => !this.isDisabled() && !this.isReadonly());
  protected readonly shownPlaceholder = computed(() => this.placeholder() ?? this.text.lookupPlaceholder);
  protected readonly canClear = computed(() => this.clearable() && this.interactive() && (this.value() !== null || this.typed() !== ''));
  protected readonly busy = computed(() => this.resolving() || this.status() === 'loading');
  protected readonly retry = computed(() => this.status() === 'error');
  protected readonly listName = computed(() => this.ariaLabel() ?? this.label() ?? this.shownPlaceholder());

  /** What the list says under its rows. */
  protected readonly statusText = computed(() => {
    switch (this.status()) {
      case 'idle':
        return this.minChars() > 0 ? formatText(this.text.lookupMinChars, { count: this.minChars() }) : this.text.lookupIdle;
      case 'loading':
        return this.text.loading;
      case 'empty':
        return this.text.lookupNoResults;
      case 'error':
        return this.text.lookupError;
      default:
        return '';
    }
  });
  /** What a screen reader is told when the results are in. */
  protected readonly announcement = computed(() => {
    const count = this.results().length;
    return this.status() !== 'ready' ? '' : count === 1 ? this.text.lookupOneResult : formatText(this.text.lookupResults, { count });
  });

  /** The questions to ask: those from typing wait for a pause, those from opening the list or trying again do not. */
  private readonly terms = new Subject<{ readonly term: string; readonly wait: boolean }>();
  private resolution: Subscription | undefined;

  /** What `readonly` shows in place of the field. */
  protected readonly readonlyText = computed(() => this.typed());

  constructor() {
    super();

    // The control holds a value, from the form or from a choice made here: what is shown must be its label.
    effect(() => {
      const value = this.value();
      untracked(() => this.follow(value));
    });

    this.terms
      .pipe(
        debounce(({ wait }) => (wait ? timer(this.debounceMs()) : of(0))),
        switchMap(({ term }) => this.ask(term)),
        takeUntilDestroyed(),
      )
      .subscribe((answer) => {
        this.status.set(answer.status);
        this.results.set(answer.options);
        // The first result is the one Enter chooses, and the keyboard has not moved yet: Tab does not keep it.
        this.navigated = false;
        if (this.open()) {
          this.nav.first();
        }
      });

    // The active row is kept in view as the arrows move it.
    afterRenderEffect({
      write: () => {
        const index = this.nav.activeIndex();
        if (this.open() && index >= 0) {
          this.popover.panelElement?.querySelector(`[id="${lookupOptionId(this.id, index)}"]`)?.scrollIntoView?.({ block: 'nearest' });
        }
      },
    });

    this.destroyed.onDestroy(() => {
      this.resolution?.unsubscribe();
      this.nav.destroy();
    });
  }

  // --- what the template calls ------------------------------------------------------------------------------------------------

  /** What the list calls to draw a check on the option that is held. */
  protected readonly held = (option: LookupOption<T>): boolean => {
    const value = this.value();
    return value !== null && value !== undefined && this.compareWith()(option.value, value);
  };

  protected onInput(event: Event): void {
    const text = (event.target as HTMLInputElement).value;
    this.typed.set(text);
    this.editing = true;

    // Emptying the field empties the control: what is not there cannot be what was chosen.
    if (text.trim() === '' && this.value() !== null) {
      this.chosen.set(null);
      this.commit(null);
    }

    this.lastTerm = text;
    if (!this.open()) {
      this.show(text, true);
    } else {
      this.terms.next({ term: text, wait: true });
    }
  }

  /** A press on the field opens the list; it never closes it, because a press is also how a person puts the cursor somewhere. */
  protected onClick(): void {
    if (this.interactive() && !this.open()) {
      this.show(this.editing ? this.typed() : '', false);
    }
  }

  protected onBlur(): void {
    // The list does not take the focus, so leaving the field while it is open is leaving the control; Tab closes it first.
    if (!this.open()) {
      this.revert();
    }
    this.touch();
  }

  protected onKeydown(event: KeyboardEvent): void {
    if (!this.interactive() || event.isComposing || event.ctrlKey || event.metaKey) {
      return;
    }

    switch (event.key) {
      case 'ArrowDown':
      case 'ArrowUp':
        if (event.altKey && event.key === 'ArrowUp') {
          return;
        }
        event.preventDefault();
        if (this.open()) {
          this.nav.handleKey(event, { homeEnd: false });
          this.navigated = true;
        } else {
          this.show(this.editing ? this.typed() : '', false);
        }
        return;
      case 'PageDown':
      case 'PageUp':
        if (this.open()) {
          event.preventDefault();
          this.nav.handleKey(event, { homeEnd: false });
          this.navigated = true;
        }
        return;
      case 'Enter':
        // While the list is open Enter is the list's: it never reaches the form. Closed, it is any text field's, and may save the form.
        if (this.open()) {
          event.preventDefault();
          this.chooseActive();
        }
        return;
      case 'Tab':
        // What was moved to with the keyboard is kept, as a native select does; what only happens to be first is not.
        if (this.open()) {
          if (this.navigated) {
            this.chooseActive();
          } else {
            this.popover.close('tab');
          }
        }
        return;
    }
  }

  protected choose(option: LookupOption<T>): void {
    this.chosen.set(option);
    this.typed.set(option.label);
    this.editing = false;
    const value = this.value();
    if (value === null || value === undefined || !this.compareWith()(option.value, value)) {
      this.commit(option.value);
    }
    this.popover.close('select');
  }

  protected tryAgain(): void {
    this.terms.next({ term: this.lastTerm, wait: false });
  }

  protected clear(): void {
    this.chosen.set(null);
    this.typed.set('');
    this.editing = false;
    if (this.value() !== null) {
      this.commit(null);
    }
    this.field()?.nativeElement.focus();
    if (this.open()) {
      this.lastTerm = '';
      this.terms.next({ term: '', wait: false });
    }
  }

  // --- the list -----------------------------------------------------------------------------------------------------------------

  private show(term: string, wait: boolean): void {
    if (!this.interactive() || this.open()) {
      return;
    }

    this.navigated = false;
    this.lastTerm = term;
    if (this.popover.open()) {
      this.nav.clear();
      this.terms.next({ term, wait });
    }
  }

  private onClosed(): void {
    this.nav.clear();
    this.navigated = false;
    this.revert();
    this.touch();
  }

  private chooseActive(): void {
    const index = this.nav.activeIndex();
    const option = this.results()[index];
    if (option) {
      this.choose(option);
    } else if (index >= 0 && this.retry()) {
      this.tryAgain();
    } else {
      this.popover.close('select');
    }
  }

  /** What the person typed and did not choose is put back: the label of what the control holds, or nothing. */
  private revert(): void {
    if (this.editing) {
      this.editing = false;
      this.typed.set(this.chosen()?.label ?? '');
    }
  }

  // --- asking -------------------------------------------------------------------------------------------------------------------

  /** What the list says to a term: a wait for more letters, a search, and what came of it. */
  private ask(term: string): Observable<Answer<T>> {
    if (term.trim().length < this.minChars()) {
      return of({ status: 'idle', options: [] });
    }

    return concat(
      of<Answer<T>>({ status: 'loading', options: [] }),
      defer(() => this.search()(term)).pipe(
        map((options): Answer<T> => ({ status: options.length > 0 ? 'ready' : 'empty', options })),
        // An expected failure is a state of the list, with a way to try again; it is not an exception.
        catchError(() => of<Answer<T>>({ status: 'error', options: [] })),
      ),
    );
  }

  // --- the value ----------------------------------------------------------------------------------------------------------------

  /** Makes what is shown agree with the value the control holds: its label, found if it is not known. */
  private follow(value: T | null): void {
    this.resolution?.unsubscribe();
    this.resolving.set(false);

    if (value === null || value === undefined) {
      this.chosen.set(null);
      this.typed.set('');
      this.editing = false;
      return;
    }

    const known = this.chosen();
    if (known !== null && this.compareWith()(known.value, value)) {
      return;
    }

    const raw: LookupOption<T> = { value, label: String(value) };
    const resolve = this.resolve();
    if (resolve === undefined) {
      this.adopt(raw);
      return;
    }

    // Until it is found, nothing is shown, and the field says it is busy; a newer value makes the answer for an older one count for nothing.
    this.chosen.set(null);
    this.typed.set('');
    this.resolving.set(true);
    this.resolution = defer(() => resolve(value))
      .pipe(take(1), defaultIfEmpty(null))
      .subscribe({
        next: (option) => this.adopt(option ?? raw),
        error: () => this.adopt(raw),
      });
  }

  /** The option of the value is known: it is what the field shows, unless the person is in the middle of typing something else. */
  private adopt(option: LookupOption<T>): void {
    this.resolving.set(false);
    this.chosen.set(option);
    if (!this.editing) {
      this.typed.set(option.label);
    }
  }
}
