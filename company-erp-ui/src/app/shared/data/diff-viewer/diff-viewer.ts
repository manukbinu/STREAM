import { NgTemplateOutlet } from '@angular/common';
import { Component, booleanAttribute, computed, inject, input, signal } from '@angular/core';
import { Button } from '../../components/button/button';
import { Icon } from '../../components/icon/icon';
import type { IconName } from '../../components/icon/icons';
import { StatusBadge, type StatusTone } from '../../display/status-badge/status-badge';
import { Tooltip } from '../../overlays/tooltip/tooltip';
import { UI_TEXT } from '../../ui-text';
import { fillText, wholeNumber } from '../format';
import { diffValues, type DiffEntry, type DiffKind } from './diff';
import { describeLeaf, propertyName, truncateText, typeName, valueLabel, type DiffLabels, type ShownValue } from './diff-format';

/** One side of a property, as it is drawn. */
interface Cell {
  readonly shown: ShownValue;
  /** What is drawn: the value, or the start of it while a long one is closed. */
  readonly text: string;
  /** There is more of it than is drawn when it is closed, or it is open and could be closed: it has a button. */
  readonly long: boolean;
  readonly open: boolean;
  /** Said when the property is one kind of value on one side and another on the other: "number" and "text". */
  readonly type: string | null;
  readonly key: string;
}

interface Row {
  readonly key: string;
  readonly name: string;
  readonly kind: DiffKind;
  readonly badge: { readonly tone: StatusTone; readonly icon: IconName | undefined; readonly label: string };
  readonly before: Cell | null;
  readonly after: Cell | null;
}

type Side = 'before' | 'after';

/**
 * What changed between two values, side by side: the properties of an old and a new JSON object, each with what it was and what it is. It is for
 * reading what a change did (the activity log's old and new values), so it is flat: read, not pressed.
 *
 * ```html
 * <erp-diff-viewer [old]="entry.oldValues" [new]="entry.newValues" [labels]="labels" />
 * ```
 *
 *  - **What is shown.** Every property that differs, and one that is on one side only: added (a new record shows all of its properties so), removed
 *    (a deleted one does), or changed. Nested objects and arrays are flattened to the path of each leaf ("Address › City", "Roles › Item 2"). The
 *    properties that are the same on both sides are left out (`hideUnchanged`, which is on), because an update records the ones that changed.
 *  - **Never colour alone.** A property says in words whether it was added, removed or changed, with a drawing; what was is struck through with a "−",
 *    what is has a "+" and is a little heavier. Nothing is `empty` or `Yes`: nothing, a blank, a list or an object with nothing in it, and a yes or
 *    no are written as words, and a day or a moment is written as a person writes it (a moment in their own time, with UTC on the pointer).
 *  - **Names.** The name of a property is made readable (`displayName` is "Display name"), unless `labels.properties` has one for its path; the
 *    value of a property is its own words when `labels.values` has them (`roleId` 5 is "Accountant"). A value that is another kind of thing than it
 *    was (the number 5 and the text "5") says what each is, because they would not otherwise be told apart.
 *  - **Long values** are wrapped, and cut short with "Show more" past `maxLength` characters or `maxLines` lines; Show less shuts it again.
 *  - **Room.** Side by side when it has room (a container query on its own width), and each property over its two values when it has not. It is a
 *    list of properties with a name, a before and an after; the words "Before" and "After" are always there for a screen reader.
 *  - **Nothing to show** is said: "No values were recorded." when there was nothing on either side, "Nothing changed." when everything is the same.
 *
 * `beforeLabel` and `afterLabel` rename the two sides ("From" and "To" for a comparison that is not a change).
 */
@Component({
  selector: 'erp-diff-viewer',
  imports: [NgTemplateOutlet, Button, Icon, StatusBadge, Tooltip],
  templateUrl: './diff-viewer.html',
  styleUrl: './diff-viewer.scss',
})
export class DiffViewer {
  protected readonly text = inject(UI_TEXT);

  /** What it was: the values before, as an object. Nothing for a record that was created. (`old` is as good a name as `new` is, as a property.) */
  readonly old = input<unknown>(null);
  /** What it is: the values after. Nothing for a record that was deleted. */
  readonly new = input<unknown>(null);
  /** The words for the properties and their values; see `DiffLabels`. */
  readonly labels = input<DiffLabels | null | undefined>(undefined);
  /** Leaves out the properties that are the same on both sides. */
  readonly hideUnchanged = input(true, { transform: booleanAttribute });
  /** The name of the list, for a screen reader. Default: "Changes". */
  readonly label = input<string | undefined>(undefined);
  readonly beforeLabel = input<string | undefined>(undefined);
  readonly afterLabel = input<string | undefined>(undefined);
  /** A value longer than this many characters, or than `maxLines` lines, is cut short. */
  readonly maxLength = input(240, { transform: wholeNumber(240, 20) });
  readonly maxLines = input(6, { transform: wholeNumber(6, 1) });

  /** Which values have been opened: by the path of the property and the side. */
  private readonly opened = signal<ReadonlySet<string>>(new Set());

  private readonly result = computed(() => diffValues(this.old(), this.new(), { hideUnchanged: this.hideUnchanged() }));

  protected readonly beforeHeading = computed(() => this.beforeLabel() ?? this.text.diffBefore);
  protected readonly afterHeading = computed(() => this.afterLabel() ?? this.text.diffAfter);

  protected readonly rows = computed<readonly Row[]>(() => {
    const labels = this.labels();
    const opened = this.opened();
    const limits = { maxLength: this.maxLength(), maxLines: this.maxLines() };

    return this.result().entries.map((entry): Row => {
      const beforeWords = valueLabel(entry, entry.before, labels);
      const afterWords = valueLabel(entry, entry.after, labels);
      return {
        key: entry.path,
        name: propertyName(entry, labels, this.text, beforeWords !== undefined || afterWords !== undefined),
        kind: entry.kind,
        badge: this.badgeOf(entry.kind),
        before: this.cellOf(entry, 'before', beforeWords, opened, limits),
        after: this.cellOf(entry, 'after', afterWords, opened, limits),
      };
    });
  });

  /** How many properties are not shown because there are too many of them. */
  protected readonly omitted = computed(() => this.result().omitted);
  protected readonly omittedText = computed(() => fillText(this.text.diffOmitted, { count: this.omitted() }));

  /** What it says when it has no rows: that nothing was recorded, or that everything is the same. */
  protected readonly emptyMessage = computed(() => (this.result().unchangedCount > 0 ? this.text.diffNothingChanged : this.text.diffNoValues));

  protected sideLabel(side: Side): string {
    return side === 'before' ? this.beforeHeading() : this.afterHeading();
  }

  protected toggle(cell: Cell): void {
    this.opened.update((current) => {
      const next = new Set(current);
      if (!next.delete(cell.key)) {
        next.add(cell.key);
      }
      return next;
    });
  }

  protected toggleLabel(row: Row, cell: Cell): string {
    return fillText(cell.open ? this.text.diffShowLessOf : this.text.diffShowMoreOf, { name: row.name });
  }

  private badgeOf(kind: DiffKind): Row['badge'] {
    switch (kind) {
      case 'added':
        return { tone: 'success', icon: 'plus', label: this.text.diffAdded };
      case 'removed':
        return { tone: 'danger', icon: 'minus', label: this.text.diffRemoved };
      case 'changed':
        return { tone: 'info', icon: 'pencil', label: this.text.diffChanged };
      default:
        return { tone: 'neutral', icon: undefined, label: this.text.diffUnchanged };
    }
  }

  private cellOf(
    entry: DiffEntry,
    side: Side,
    words: string | undefined,
    opened: ReadonlySet<string>,
    limits: { readonly maxLength: number; readonly maxLines: number },
  ): Cell | null {
    const leaf = side === 'before' ? entry.before : entry.after;
    if (leaf === null) {
      return null;
    }

    const shown = describeLeaf(leaf, this.text, words);
    const key = `${entry.path}|${side}`;
    const open = opened.has(key);
    const cut = shown.kind === 'text' ? truncateText(shown.text, limits) : { text: shown.text, cut: false };
    return {
      shown,
      text: open || !cut.cut ? shown.text : cut.text,
      long: cut.cut,
      open: open && cut.cut,
      type: entry.typeChanged ? typeName(leaf, this.text) : null,
      key,
    };
  }
}
