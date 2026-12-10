import { Component, computed, signal } from '@angular/core';
import { FormControl, ReactiveFormsModule } from '@angular/forms';
import {
  Button,
  Card,
  DateRangePicker,
  DiffViewer,
  Disclosure,
  KeysetPaginator,
  Timeline,
  TimelineDetail,
  type DateRange,
  type TimelineEvent,
} from '@erp/ui';
import { CONTEXT, CREATED, HISTORY, KIT_TODAY, NESTED, RANGE_OF_THE_YEAR, TYPES, UPDATED, UPDATED_LABELS } from './activity-sample';

/**
 * The UI kit's cards for what Stage 7 added to the library: the date range picker, the diff viewer, the timeline, the keyset paginator and the disclosure.
 * The page (ui-kit.html) only places it.
 *
 * Hover and the focus ring cannot be shown on a still page: press Tab to see the ring, and point at a time in the timeline to see it in UTC. The
 * fields marked invalid are real controls that were touched with a wrong value, so what they show is what a form shows after a failed Save.
 */
@Component({
  selector: 'erp-kit-activity',
  imports: [ReactiveFormsModule, Button, Card, DateRangePicker, DiffViewer, Disclosure, KeysetPaginator, Timeline, TimelineDetail],
  templateUrl: './activity-section.html',
  styleUrl: './activity-section.scss',
})
export class KitActivitySection {
  protected readonly today = KIT_TODAY;

  // --- date range picker ---
  /** A range with no form, bound both ways. */
  protected readonly range = signal<DateRange | null>({ from: '2026-12-01', to: '2026-12-10' });
  protected readonly rangeText = computed(() => {
    const range = this.range();
    return `from ${range?.from ?? 'nothing'} to ${range?.to ?? 'nothing'}`;
  });
  protected readonly openRange = signal<DateRange | null>({ from: '2026-12-01', to: null });
  /** A range in a form, the wrong way round, as it is after a failed Save: the message is there, and the form is invalid. */
  protected readonly reversed = new FormControl<DateRange | null>({ from: '2026-12-31', to: '2026-12-01' });
  protected readonly wholeYear = new FormControl<DateRange | null>(RANGE_OF_THE_YEAR);
  protected readonly disabledRange = new FormControl<DateRange | null>({ value: RANGE_OF_THE_YEAR, disabled: true });
  protected readonly readonlyRange = new FormControl<DateRange | null>(RANGE_OF_THE_YEAR);
  protected readonly nothingRange = new FormControl<DateRange | null>(null);

  constructor() {
    this.reversed.markAsTouched();
  }

  // --- diff viewer ---
  protected readonly updated = UPDATED;
  protected readonly updatedLabels = UPDATED_LABELS;
  protected readonly created = CREATED;
  protected readonly nested = NESTED;
  protected readonly types = TYPES;
  protected readonly context = CONTEXT;
  protected readonly showUnchanged = signal(false);

  // --- timeline ---
  protected readonly history = HISTORY;
  protected readonly shown = signal(4);
  protected readonly events = computed<readonly TimelineEvent[]>(() => this.history.slice(0, this.shown()));
  protected readonly opened = signal<ReadonlySet<number>>(new Set());
  protected readonly retried = signal(0);

  protected showOlder(): void {
    this.shown.update((count) => Math.min(count + 2, this.history.length));
  }

  protected toggle(id: number | string): void {
    this.opened.update((current) => {
      const next = new Set(current);
      if (!next.delete(Number(id))) {
        next.add(Number(id));
      }
      return next;
    });
  }

  protected isOpen(id: number | string): boolean {
    return this.opened().has(Number(id));
  }

  // --- keyset paginator ---
  protected readonly pageSize = signal(50);
  protected readonly where = signal<'newest' | 'middle' | 'oldest'>('middle');
  protected readonly keysetSummary = computed(
    () => `50 entries, from 10 Dec 2026, 13:30 back to 9 Dec 2026, 08:12 (${this.where() === 'newest' ? 'the newest page' : this.where() === 'oldest' ? 'the last page' : 'a page in the middle'})`,
  );

  protected go(where: 'newest' | 'older' | 'newer'): void {
    this.where.update((current) => (where === 'newest' ? 'newest' : where === 'older' ? (current === 'newest' ? 'middle' : 'oldest') : current === 'oldest' ? 'middle' : 'newest'));
  }
}
