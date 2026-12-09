import { DOCUMENT, Component, DestroyRef, ElementRef, afterNextRender, computed, effect, inject, input, output, untracked } from '@angular/core';
import { Button } from '../../components/button/button';
import { IconButton } from '../../components/button/icon-button';
import { Icon } from '../../components/icon/icon';
import type { IconName } from '../../components/icon/icons';
import { UI_TEXT } from '../../ui-text';
import { MAX_LEAVE_MS } from '../internal/leave';
import type { Toast, ToastTone } from './notification-service';

const ICON: Record<ToastTone, IconName> = {
  info: 'info',
  success: 'circle-check',
  warning: 'triangle-alert',
  danger: 'circle-alert',
};

/** When a person has had the pointer or the focus on a toast, it stays at least this long after they leave: enough to finish reading. */
export const MIN_TIME_LEFT_MS = 1_000;

/**
 * One toast on screen, with its own clock. It dismisses itself when its time is up, unless the pointer is over it or the keyboard
 * focus is inside it: then the clock stops, and when both have left it goes on with the time that remained. Escape in a toast
 * dismisses it, and running its action dismisses it too. Internal to `erp-toast-host`.
 *
 * It does not announce itself: the host does that, in live regions that were there before the toast.
 */
@Component({
  selector: 'erp-toast',
  imports: [Button, Icon, IconButton],
  templateUrl: './toast.html',
  styleUrl: './toast.scss',
  host: {
    '[attr.data-tone]': 'toast().tone',
    '[attr.data-leaving]': 'leaving() ? "" : null',
    '(pointerenter)': 'setHovered(true)',
    '(pointerleave)': 'setHovered(false)',
    '(focusin)': 'onFocusIn($event)',
    '(focusout)': 'onFocusOut($event)',
    '(keydown.escape)': 'onEscape($event)',
    '(animationend)': 'onAnimationEnd($event)',
  },
})
export class ToastItem {
  private readonly host = inject<ElementRef<HTMLElement>>(ElementRef).nativeElement;
  private readonly document = inject(DOCUMENT);
  protected readonly text = inject(UI_TEXT);

  readonly toast = input.required<Toast>();
  /** The toast has been dismissed and is fading out. */
  readonly leaving = input(false);

  /** The person, or the clock, dismissed it. */
  readonly dismissed = output<void>();
  /** It has finished fading out and can be removed. */
  readonly gone = output<void>();

  protected readonly icon = computed(() => ICON[this.toast().tone]);

  /** Milliseconds left on the clock; `null` for a toast that stays. */
  private remaining: number | null = null;
  private startedAt = 0;
  private timer: ReturnType<typeof setTimeout> | undefined;
  private leaveTimer: ReturnType<typeof setTimeout> | undefined;
  private hovered = false;
  private focused = false;
  /** What had focus before it went into the toast, so that focus can go back when the toast goes. */
  private previousFocus: HTMLElement | null = null;

  constructor() {
    afterNextRender(() => {
      this.remaining = this.toast().duration;
      this.resume();
    });

    effect(() => {
      if (this.leaving()) {
        untracked(() => {
          this.pause();
          // The stylesheet's exit animation ends it; this is for when there is no animation to end.
          this.leaveTimer = setTimeout(() => this.gone.emit(), MAX_LEAVE_MS);
        });
      }
    });

    inject(DestroyRef).onDestroy(() => {
      clearTimeout(this.timer);
      clearTimeout(this.leaveTimer);
    });
  }

  protected dismiss(): void {
    this.pause();
    const active = this.document.activeElement;
    // Focus that was in the toast would be lost with it: give it back to what had it before.
    if (active && this.host.contains(active) && this.previousFocus?.isConnected) {
      this.previousFocus.focus();
    }
    this.dismissed.emit();
  }

  protected runAction(): void {
    try {
      this.toast().action?.run();
    } finally {
      this.dismiss();
    }
  }

  protected setHovered(hovered: boolean): void {
    this.hovered = hovered;
    this.update();
  }

  protected onFocusIn(event: FocusEvent): void {
    this.focused = true;
    if (event.relatedTarget instanceof HTMLElement && !this.host.contains(event.relatedTarget)) {
      this.previousFocus = event.relatedTarget;
    }
    this.update();
  }

  protected onFocusOut(event: FocusEvent): void {
    this.focused = event.relatedTarget instanceof Node && this.host.contains(event.relatedTarget);
    this.update();
  }

  protected onEscape(event: Event): void {
    // Not heard by a modal underneath: Escape here is for the toast.
    event.stopPropagation();
    event.preventDefault();
    this.dismiss();
  }

  protected onAnimationEnd(event: AnimationEvent): void {
    if (this.leaving() && event.target === this.host) {
      this.gone.emit();
    }
  }

  /** The clock runs while neither the pointer nor the focus is on the toast. */
  private update(): void {
    if (this.hovered || this.focused) {
      this.pause();
    } else {
      this.resume();
    }
  }

  private resume(): void {
    if (this.remaining === null || this.timer !== undefined || this.hovered || this.focused || this.leaving()) {
      return;
    }
    this.startedAt = Date.now();
    this.timer = setTimeout(() => this.dismiss(), this.remaining);
  }

  private pause(): void {
    if (this.timer === undefined) {
      return;
    }
    clearTimeout(this.timer);
    this.timer = undefined;
    this.remaining = Math.max((this.remaining ?? 0) - (Date.now() - this.startedAt), MIN_TIME_LEFT_MS);
  }
}
