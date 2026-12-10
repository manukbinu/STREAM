import {
  Component,
  DestroyRef,
  DoCheck,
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
  isDevMode,
  model,
  signal,
  untracked,
  viewChild,
} from '@angular/core';
import { type AbstractControl, type ControlValueAccessor, NgControl, type ValidationErrors, Validators } from '@angular/forms';
import type { Subscription } from 'rxjs';
import { IconButton } from '../../components/button/icon-button';
import { Icon } from '../../components/icon/icon';
import type { IconName } from '../../components/icon/icons';
import { ModalSizing } from '../../modal/modal-sizing';
import { UI_TEXT } from '../../ui-text';
import { uniqueId } from '../internal/ids';
import { ListNavigation } from '../internal/list-navigation';
import { normalizeText } from '../internal/text';
import { PopoverController } from '../popover/popover-controller';
import { SelectList, optionId } from './select-list';

export type SelectVariant = 'field' | 'chip';
export type SelectSize = 'sm' | 'md' | 'lg';

/** One choice in a select. `value` is what the control holds; `label` is what the person reads. */
export interface SelectOption<T = unknown> {
  readonly value: T;
  readonly label: string;
  /** A second, quieter line under the label. */
  readonly description?: string;
  readonly icon?: IconName;
  readonly disabled?: boolean;
  /** A `font-family` to show the option's words in, as a list of fonts shows each in its own face. It is the screen's own, never typed by a person. */
  readonly fontFamily?: string;
}

/** Where the active option starts when the list opens. */
type StartAt = 'selected' | 'first' | 'last';

/** A key that types a character: one that is not a command, and that is not a key with a name ("Enter", "ArrowDown"). */
const isCharacter = (event: KeyboardEvent): boolean => event.key.length === 1 && !event.ctrlKey && !event.metaKey && !event.altKey;

const isRecord = (value: unknown): value is Record<string, unknown> => typeof value === 'object' && value !== null;

/** The words in an error: the string itself, or the `message` of an object. */
const messageOf = (error: unknown): string | null =>
  typeof error === 'string' ? error : isRecord(error) && typeof error['message'] === 'string' ? error['message'] : null;

/**
 * A dropdown that chooses one thing from a list. It is a form control: use it with `formControlName`, `[formControl]` or `ngModel`, or
 * without a form, with `[(value)]`.
 *
 * Two looks, one behaviour:
 *  - `field`: a label above, an inset well like the text input, a chevron, a hint, and one line under it that is reserved for the
 *    validation message, so that a message appearing moves nothing;
 *  - `chip`: a small raised pill with no label and no message, for a bar of context such as the company, branch and financial year.
 *    `ariaLabel` is its name ("Branch: Head Office") and must be given.
 *
 * It follows the WAI-ARIA select-only combobox: the trigger keeps the focus, and Enter, Space or an arrow opens the list; the arrows,
 * Home, End and Page Up and Down move through it, typing jumps to an option, Enter chooses, Escape closes without choosing and Tab
 * closes and moves on (keeping an option that was moved to with the keyboard). A disabled option is skipped. With `searchable` the
 * focus moves to a search box at the top of the list, and the options filter as the person types. The list is a glass panel in the
 * overlay container, so it opens above a modal and Escape closes it without closing the modal.
 */
@Component({
  selector: 'erp-select',
  imports: [Icon, IconButton, SelectList],
  templateUrl: './select.html',
  styleUrl: './select.scss',
  host: { '[attr.data-variant]': 'variant()' },
})
export class Select<T = unknown> implements ControlValueAccessor, DoCheck {
  private readonly ngControl = inject(NgControl, { self: true, optional: true });
  private readonly injector = inject(Injector);
  protected readonly text = inject(UI_TEXT);

  /** What can be chosen. */
  readonly options = input<readonly SelectOption<T>[]>([]);
  /** The label above a `field`. */
  readonly label = input<string | undefined>(undefined);
  /** A line of help under a `field`; a validation message takes its place while there is one. */
  readonly hint = input<string | undefined>(undefined);
  /** What it shows while nothing is chosen. Default: the library's "Select". */
  readonly placeholder = input<string | undefined>(undefined);
  readonly variant = input<SelectVariant>('field');
  /** `md` for a field, `sm` for a chip, unless asked otherwise. */
  readonly size = input<SelectSize | undefined>(undefined);
  /** A search box at the top of the list that filters the options. */
  readonly searchable = input(false, { transform: booleanAttribute });
  /** The options are on their way: the list shows that it is busy. */
  readonly loading = input(false, { transform: booleanAttribute });
  /** What the list says when there is nothing to choose. Default: the library's "No options". */
  readonly emptyText = input<string | undefined>(undefined);
  /** The accessible name. Required for a `chip`, which has no label; it reads "name: chosen option". */
  readonly ariaLabel = input<string | undefined>(undefined);
  /** An icon at the start of the control: for a chip, the kind of thing it chooses (a company, a date). */
  readonly icon = input<IconName | undefined>(undefined);
  /** Shows the value and nothing else: it cannot be opened or changed. */
  readonly readonly = input(false, { transform: booleanAttribute });
  /** Adds a button that empties the control. */
  readonly clearable = input(false, { transform: booleanAttribute });
  /** How two values are told to be the same one, for values that are objects. Default: `Object.is`. */
  readonly compareWith = input<(a: T, b: T) => boolean>(Object.is);
  /** Marks the field required even when the control has no `required` validator (one that has it is marked without this). */
  readonly required = input(false, { transform: booleanAttribute });
  /** For use without a form; with one, the control holds the value. */
  readonly disabled = input(false, { transform: booleanAttribute });
  /** The chosen value; `null` when nothing is. Two-way, for use without a form. */
  readonly value = model<T | null>(null);

  private readonly triggerRef = viewChild.required<ElementRef<HTMLButtonElement>>('trigger');
  private readonly panelTemplate = viewChild.required<TemplateRef<unknown>>('panel');

  protected readonly uid = uniqueId('erp-select');
  protected readonly triggerId = `${this.uid}-trigger`;
  protected readonly labelId = `${this.uid}-label`;
  protected readonly messageId = `${this.uid}-message`;
  protected readonly listboxId = `${this.uid}-list`;

  private readonly popover = new PopoverController({
    anchor: () => this.triggerRef().nativeElement,
    trigger: () => this.triggerRef().nativeElement,
    template: () => this.panelTemplate(),
    placement: () => 'bottom-start',
    matchWidth: () => true,
    // The list sits below a search box, so the panel itself has no role: the list inside it is the listbox.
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

  /** What the list shows: every option, or those that match what was typed in the search box. */
  protected readonly visible = computed<readonly SelectOption<T>[]>(() => {
    const options = this.options();
    const needle = normalizeText(this.query().trim());
    if (!this.searchable() || needle === '') {
      return options;
    }
    return options.filter(
      (option) => normalizeText(option.label).includes(needle) || (option.description !== undefined && normalizeText(option.description).includes(needle)),
    );
  });

  protected readonly nav = new ListNavigation(() => this.visible());
  protected readonly activeId = computed(() => (this.open() && this.nav.activeIndex() >= 0 ? optionId(this.uid, this.nav.activeIndex()) : null));

  protected readonly hasValue = computed(() => this.value() !== null && this.value() !== undefined);
  /** The option the value belongs to. A value that is not among the options leaves nothing chosen. */
  protected readonly selected = computed<SelectOption<T> | null>(() => {
    const value = this.value();
    if (value === null || value === undefined) {
      return null;
    }
    const same = this.compareWith();
    return this.options().find((option) => same(option.value, value)) ?? null;
  });
  protected readonly shownSize = computed<SelectSize>(() => this.size() ?? (this.variant() === 'chip' ? 'sm' : 'md'));
  protected readonly shownPlaceholder = computed(() => this.placeholder() ?? this.text.selectPlaceholder);
  /** What the control shows: the chosen label, the placeholder while nothing is chosen, and nothing for a value that is not in the list. */
  protected readonly shownText = computed(() => this.selected()?.label ?? (this.hasValue() ? '' : this.shownPlaceholder()));
  protected readonly leadingIcon = computed(() => this.icon() ?? this.selected()?.icon);
  protected readonly emptyMessage = computed(() =>
    this.options().length > 0 && this.visible().length === 0 ? this.text.noMatches : (this.emptyText() ?? this.text.noOptions),
  );
  /** What the list says under its options: that it is busy, or that there is nothing in it. */
  protected readonly statusText = computed(() => (this.loading() ? this.text.loading : this.visible().length === 0 ? this.emptyMessage() : ''));

  // --- the form control, as signals ------------------------------------------------------------------------------------------
  // The control changes outside Angular's knowledge (it becomes touched, invalid, enabled), so a version number is bumped on each of
  // its events and every state below reads it. Without that the view would not refresh in a zoneless application.
  private readonly version = signal(0);
  private readonly formDisabled = signal(false);
  private watched: AbstractControl | null = null;
  private watching: Subscription | undefined;
  private changed: (value: T | null) => void = () => undefined;
  private touch: () => void = () => undefined;

  private control(): AbstractControl | null {
    this.version();
    return this.ngControl?.control ?? null;
  }

  protected readonly isDisabled = computed(() => this.disabled() || this.formDisabled());
  /** Whether a person can open it. */
  protected readonly interactive = computed(() => !this.isDisabled() && !this.readonly());
  protected readonly isRequired = computed(() => this.required() || (this.control()?.hasValidator(Validators.required) ?? false));
  protected readonly errorText = computed(() => {
    const control = this.control();
    const errors = control?.errors;
    // A message the server sent is shown at once; any other waits until the person has been in the field.
    if (!control || !errors || !(control.touched || errors['server'] !== undefined)) {
      return null;
    }
    return this.messageFor(errors);
  });
  protected readonly invalid = computed(() => this.errorText() !== null);

  /** The accessible name when there is no visible label to point at. A chip's name says what is chosen too. */
  protected readonly accessibleName = computed(() => {
    const name = this.ariaLabel();
    if (this.variant() === 'chip') {
      return name ? [name, this.shownText()].filter(Boolean).join(': ') : null;
    }
    return this.label() ? null : (name ?? null);
  });
  protected readonly labelledBy = computed(() => (this.variant() === 'field' && this.label() ? this.labelId : null));
  /** The name of the list, which is the name of the control. */
  protected readonly listName = computed(() => this.ariaLabel() ?? (this.label() ? null : this.shownPlaceholder()));
  protected readonly showClear = computed(() => this.clearable() && this.hasValue() && this.interactive());

  /** An option was moved to with the keyboard since the list opened: Tab keeps it, as it does in a native select. */
  private navigated = false;
  /** Space was handled on its way down, so its release must not press the button as well. */
  private spaceHandled = false;

  constructor() {
    if (this.ngControl) {
      // No NG_VALUE_ACCESSOR provider: that would make the control and this component ask each other for themselves.
      this.ngControl.valueAccessor = this;
    }

    // A chip has no label, so without an `ariaLabel` it has no name at all: say so while the application is being built.
    if (isDevMode()) {
      effect(() => {
        if (this.variant() === 'chip' && !this.ariaLabel()) {
          console.warn('erp-select: a chip has no label of its own, so it needs an ariaLabel, which is its accessible name.');
        }
      });
    }

    // A field in a modal says what it weighs, so that the modal can pick its size. A chip is not a form field.
    const sizing = inject(ModalSizing, { optional: true });
    effect((onCleanup) => {
      if (sizing && this.variant() === 'field') {
        onCleanup(sizing.register(1));
      }
    });

    // Options that arrive or go while the list is open: the active one may no longer be there.
    effect(() => {
      this.visible();
      untracked(() => {
        if (this.open() && !this.nav.isEnabled(this.nav.activeIndex())) {
          this.activate('selected');
        }
      });
    });

    // The active option is kept in view as the arrows move it.
    afterRenderEffect({
      write: () => {
        const index = this.nav.activeIndex();
        if (this.open() && index >= 0) {
          this.popover.panelElement?.querySelector(`[id="${optionId(this.uid, index)}"]`)?.scrollIntoView?.({ block: 'nearest' });
        }
      },
    });

    inject(DestroyRef).onDestroy(() => {
      this.watching?.unsubscribe();
      this.nav.destroy();
    });
  }

  ngDoCheck(): void {
    const control = this.ngControl?.control ?? null;
    if (control === this.watched) {
      return;
    }

    this.watching?.unsubscribe();
    this.watched = control;
    this.watching = control?.events.subscribe(() => this.version.update((version) => version + 1));
    this.version.update((version) => version + 1);
  }

  // --- ControlValueAccessor ---------------------------------------------------------------------------------------------------

  writeValue(value: T | null | undefined): void {
    this.value.set(value ?? null);
  }

  registerOnChange(fn: (value: T | null) => void): void {
    this.changed = fn;
  }

  registerOnTouched(fn: () => void): void {
    this.touch = fn;
  }

  setDisabledState(isDisabled: boolean): void {
    this.formDisabled.set(isDisabled);
  }

  /** Puts the focus on the control. */
  focus(): void {
    this.triggerRef().nativeElement.focus();
  }

  // --- what the template calls ------------------------------------------------------------------------------------------------

  protected isSelected(option: SelectOption<T>): boolean {
    const value = this.value();
    return value !== null && value !== undefined && this.compareWith()(option.value, value);
  }

  /** What the list calls to draw a check on the chosen option. */
  protected readonly selectedCheck = (option: SelectOption<T>): boolean => this.isSelected(option);

  protected onTriggerClick(): void {
    if (!this.interactive()) {
      return;
    }
    if (this.open()) {
      this.popover.close('toggle');
    } else {
      this.show('selected');
    }
  }

  protected onTriggerBlur(): void {
    // The focus goes to the search box while the list is open; that is not leaving the control.
    if (!this.open()) {
      this.touch();
    }
  }

  protected onTriggerKeydown(event: KeyboardEvent): void {
    if (!this.interactive() || event.ctrlKey || event.metaKey) {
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
    this.query.set(text);
    // What was typed changes what is in the list, so the active option starts again at the top, and is one that the person has not
    // moved to: Tab must not keep it.
    this.nav.first();
    this.navigated = false;
  }

  protected choose(option: SelectOption<T>): void {
    if (option.disabled) {
      return;
    }
    this.commit(option);
    this.popover.close('select');
  }

  protected clear(): void {
    this.value.set(null);
    this.changed(null);
    this.touch();
    this.focus();
  }

  // --- keyboard ---------------------------------------------------------------------------------------------------------------

  private onClosedKeydown(event: KeyboardEvent): void {
    if (event.altKey && event.key !== 'ArrowDown') {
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
    }

    if (isCharacter(event)) {
      event.preventDefault();
      if (this.searchable()) {
        // Typing starts a search: the character is the first letter of it.
        this.show('first', event.key);
      } else {
        this.typeWhileClosed(event.key);
      }
    }
  }

  /** Typing on a closed select chooses, as a native one does: the next option that starts with what was typed. */
  private typeWhileClosed(character: string): void {
    if (!this.nav.typing) {
      // A new word starts from the chosen option, so that typing the same letter again goes on to the next one.
      const selected = this.selected();
      const index = selected ? this.visible().indexOf(selected) : -1;
      if (index >= 0) {
        this.nav.set(index);
      } else {
        this.nav.clear();
      }
    }
    if (this.nav.typeahead(character)) {
      this.commit(this.visible()[this.nav.activeIndex()]);
    }
  }

  private onOpenKeydown(event: KeyboardEvent, from: 'trigger' | 'search'): void {
    if (event.altKey && event.key !== 'ArrowUp') {
      return;
    }

    switch (event.key) {
      case 'Tab':
        // What was moved to with the keyboard is kept, as a native select does. The focus goes back to the control first, so that
        // Tab goes on from the control and not from a list that is far away in the page.
        if (this.navigated) {
          this.chooseActive();
        }
        this.popover.close('tab', { restoreFocus: true });
        return;
      case 'Enter':
        event.preventDefault();
        this.chooseActive();
        return;
      case ' ':
        // In the search box, and in the middle of a word typed on the control, a space is a character.
        if (from === 'trigger' && !this.nav.typing) {
          event.preventDefault();
          this.spaceHandled = true;
          this.chooseActive();
          return;
        }
        break;
      case 'ArrowUp':
        if (event.altKey) {
          event.preventDefault();
          this.chooseActive();
          return;
        }
        break;
    }

    if (this.nav.handleKey(event, { homeEnd: from === 'trigger' })) {
      event.preventDefault();
      this.navigated = true;
    } else if (from === 'trigger' && isCharacter(event)) {
      event.preventDefault();
      if (this.searchable()) {
        // The search box takes the focus in a moment; what is typed before it does is the start of the search, not a jump to an option.
        this.query.update((query) => query + event.key);
        this.navigated = false;
        this.nav.first();
      } else {
        this.navigated = this.nav.typeahead(event.key) || this.navigated;
      }
    }
  }

  // --- opening and closing ----------------------------------------------------------------------------------------------------

  private show(startAt: StartAt, typed = ''): void {
    if (!this.interactive() || this.open()) {
      return;
    }

    this.query.set(typed);
    this.navigated = false;
    if (this.popover.open()) {
      this.activate(startAt);
    }
  }

  /** Makes an option active: the chosen one, or the first or last that can be chosen. */
  private activate(startAt: StartAt): void {
    if (startAt === 'last') {
      this.nav.last();
      return;
    }

    if (startAt === 'selected') {
      const selected = this.selected();
      const index = selected ? this.visible().indexOf(selected) : -1;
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
    this.navigated = false;
    this.touch();
  }

  private chooseActive(): void {
    const option = this.visible()[this.nav.activeIndex()];
    if (option && !option.disabled) {
      this.choose(option);
    } else {
      this.popover.close('select');
    }
  }

  /** Makes `option` the value, telling the form only when it is a change. */
  private commit(option: SelectOption<T>): void {
    if (this.isSelected(option)) {
      return;
    }
    this.value.set(option.value);
    this.changed(option.value);
  }

  private messageFor(errors: ValidationErrors): string {
    // What the server said comes first: it is the most specific.
    const server = messageOf(errors['server']);
    if (server) {
      return server;
    }
    if (errors['required']) {
      return this.text.selectRequired;
    }
    for (const error of Object.values(errors)) {
      const message = messageOf(error);
      if (message) {
        return message;
      }
    }
    return this.text.selectInvalid;
  }
}
