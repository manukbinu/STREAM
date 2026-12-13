import { Component, ElementRef, booleanAttribute, computed, inject, input, output, signal, viewChild } from '@angular/core';
import { Alert } from '../../components/alert/alert';
import { Button } from '../../components/button/button';
import { IconButton } from '../../components/button/icon-button';
import { Skeleton } from '../../components/skeleton/skeleton';
import { fillText } from '../../data/format';
import { EmptyState } from '../../display/empty-state/empty-state';
import { UI_TEXT } from '../../ui-text';
import { Popover } from '../popover/popover';
import { relativeTime } from './relative-time';

/** What the bell needs to know of each thing the person was told. A screen's own item can carry more (where it leads): the bell hands it back as it is. */
export interface InboxItem {
  readonly id: number;
  readonly title: string;
  /** A line or two more, under the title. */
  readonly body?: string | null;
  /** When it was made, as an ISO moment: shown as how long ago. */
  readonly createdAt: string;
  readonly isRead: boolean;
}

/** The count on the bell never grows wider than this many digits: more than 99 is "99+" (the name of the bell still says the true number). */
const MOST_SHOWN = 99;

/** How many placeholder rows a panel that is loading for the first time shows. */
const PLACEHOLDERS = [0, 1, 2];

/**
 * The bell in the top bar: a button with the number of things the person has not read, which opens a glass panel that lists them: the title, a line or
 * two of what it says, how long ago, and a mark for what is unread (a dot, and the word for a screen reader: never the dot alone). It owns nothing: the
 * screen gives it `items` and `unreadCount`, asks for them again when the panel `opened`, and hears of what the person did.
 *
 * ```html
 * <erp-inbox-bell [items]="inbox.items()" [unreadCount]="inbox.unreadCount()" [loading]="inbox.loading()" [error]="inbox.error()"
 *                 (opened)="inbox.load()" (retry)="inbox.load()" (itemSelected)="open($event)" (markAllRead)="inbox.markAllRead()" />
 * ```
 *
 * - The button's name is "Notifications", and "Notifications, 3 unread" while something is unread; the count drawn on it is for the eye and is not read twice.
 * - The panel is the library's popover (a dialog: Escape closes it and focus goes back to the bell). It says it is loading (placeholder rows, and
 *   `aria-busy`) only while it has nothing to show, so what is there is not blanked while it is asked for again; it says why it failed, with a button
 *   that asks again (`retry`); and "You are all caught up." when there is nothing.
 * - Choosing an item closes the panel and hands the item back (`itemSelected`); "Mark all as read" keeps it open, so the person sees them become read.
 */
@Component({
  selector: 'erp-inbox-bell',
  imports: [Alert, Button, EmptyState, IconButton, Popover, Skeleton],
  templateUrl: './inbox-bell.html',
  styleUrl: './inbox-bell.scss',
})
export class InboxBell<T extends InboxItem = InboxItem> {
  protected readonly text = inject(UI_TEXT);

  readonly items = input<readonly T[]>([]);
  /** How many the person has not read. It can be more than the items that are shown. */
  readonly unreadCount = input(0);
  /** The items are being asked for. */
  readonly loading = input(false, { transform: booleanAttribute });
  /** Why they could not be had, in a sentence for a person. */
  readonly error = input<string | null | undefined>(undefined);

  /** The panel was opened: the screen asks for what is in it now. */
  readonly opened = output<void>();
  /** The person chose an item. The panel has closed. */
  readonly itemSelected = output<T>();
  readonly markAllRead = output<void>();
  /** The person asked again after a failure. */
  readonly retry = output<void>();

  private readonly popover = viewChild.required(Popover);
  private readonly host = inject<ElementRef<HTMLElement>>(ElementRef);

  /** What "how long ago" is measured from: when the panel was last opened, so that the times do not change under the person's eyes while they read. */
  private readonly now = signal(new Date());

  protected readonly name = computed(() => (this.unreadCount() > 0 ? fillText(this.text.inboxBellUnread, { count: this.unreadCount() }) : this.text.inboxBell));
  protected readonly count = computed(() => (this.unreadCount() > MOST_SHOWN ? `${MOST_SHOWN}+` : String(this.unreadCount())));
  protected readonly placeholders = PLACEHOLDERS;
  /** Placeholder rows only while there is nothing to show. */
  protected readonly waiting = computed(() => this.loading() && this.items().length === 0 && !this.error());

  protected onOpened(): void {
    this.now.set(new Date());
    this.opened.emit();
  }

  protected when(item: T): string {
    return relativeTime(item.createdAt, this.now(), this.text);
  }

  protected select(item: T): void {
    // Closing first gives the focus back to the bell: what the screen does with the item (go somewhere) is then free to move it.
    this.popover().hide();
    this.itemSelected.emit(item);
  }

  /** Puts the focus on the bell, for a screen that closed the panel itself. */
  focus(): void {
    this.host.nativeElement.querySelector<HTMLElement>('button')?.focus();
  }
}
