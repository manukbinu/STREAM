import { DIALOG_DATA } from '@angular/cdk/dialog';
import { NgComponentOutlet, NgTemplateOutlet } from '@angular/common';
import { Component, DestroyRef, ElementRef, Injector, Type, afterNextRender, inject, signal, viewChild } from '@angular/core';
import { IconButton } from '../../components/button/icon-button';
import { firstField, firstFocusable } from '../../modal/modal-focus';
import { UI_TEXT } from '../../ui-text';
import { DrawerRef, DrawerRefImpl } from './drawer-ref';

/** The longest a drawer waits for its exit animation. Whatever happens to the animation, a drawer that was told to close does. */
export const MAX_DRAWER_EXIT_WAIT_MS = 600;

/** What DrawerService gives the shell when it opens it. */
export interface DrawerPayload {
  readonly ref: DrawerRefImpl;
  readonly component: Type<unknown>;
  readonly parent: Injector | null;
}

/**
 * The shell every drawer shares: a glass sheet over a dimmed page, with a header that has the title and the close button, a body that
 * scrolls and a footer that stays in view. The CDK dialog creates it (which gives it the focus trap, the focus's return and the
 * `aria-modal` dialog); the component the feature supplied is created inside the body and finds what it needs with `injectDrawer()`. It is
 * not exported: a feature never builds a drawer, it asks `DrawerService` for one.
 *
 * Glass is the panel's background only: what scrolls is the body inside it, which is flat (docs/adr/0014).
 */
@Component({
  selector: 'erp-drawer',
  imports: [NgComponentOutlet, NgTemplateOutlet, IconButton],
  templateUrl: './drawer.html',
  styleUrl: './drawer.scss',
})
export class Drawer {
  private readonly payload = inject<DrawerPayload>(DIALOG_DATA);
  private readonly destroyRef = inject(DestroyRef);

  protected readonly text = inject(UI_TEXT);
  protected readonly ref = this.payload.ref;
  protected readonly component = this.payload.component;
  /** What the content component is created from: the drawer's own handle, on top of the opener's injector. */
  protected readonly injector = Injector.create({
    providers: [{ provide: DrawerRef, useValue: this.ref }],
    parent: this.payload.parent ?? inject(Injector),
  });

  private readonly scrim = viewChild.required<ElementRef<HTMLElement>>('scrim');
  private readonly body = viewChild.required<ElementRef<HTMLElement>>('body');

  protected readonly moreAbove = signal(false);
  protected readonly moreBelow = signal(false);
  private pressedOnScrim = false;

  constructor() {
    this.ref.setExit(() => this.playExit());

    afterNextRender(() => {
      this.focusInitial();
      this.measure();
      this.watchBody();
    });
  }

  /** Whether there is more to scroll above and below, for the soft shadow under the header and over the footer. */
  protected measure(): void {
    const body = this.body().nativeElement;
    this.moreAbove.set(body.scrollTop > 1);
    this.moreBelow.set(body.scrollTop + body.clientHeight < body.scrollHeight - 1);
  }

  /** A press only counts if it started and ended on the dimmed page: dragging out of the sheet while selecting text must not close it. */
  protected scrimPressed(event: PointerEvent): void {
    this.pressedOnScrim = event.target === event.currentTarget;
  }

  protected scrimClicked(event: MouseEvent): void {
    const direct = this.pressedOnScrim && event.target === event.currentTarget;
    this.pressedOnScrim = false;
    if (direct) {
      this.ref.close();
    }
  }

  /**
   * What gets focus: the first field of the content; else the first thing in the footer; else the first thing in the body; else the close
   * button. Focus returns to what had it when the drawer closes (the CDK does it).
   */
  private focusInitial(): void {
    const scrim = this.scrim().nativeElement;
    const footer = scrim.querySelector<HTMLElement>('.footer');
    const target =
      firstField(this.body().nativeElement) ??
      (footer && firstFocusable(footer)) ??
      firstFocusable(this.body().nativeElement) ??
      scrim.querySelector<HTMLElement>('.close button');
    target?.focus();
  }

  private watchBody(): void {
    if (typeof ResizeObserver === 'undefined') {
      return;
    }

    const body = this.body().nativeElement;
    const observer = new ResizeObserver(() => this.measure());
    observer.observe(body);
    if (body.firstElementChild) {
      observer.observe(body.firstElementChild);
    }
    this.destroyRef.onDestroy(() => observer.disconnect());
  }

  /**
   * Plays the exit animation and resolves when it is over. Asking the browser what is running (instead of guessing a duration) means a
   * person who asked for reduced motion, whose animations last no time, is not kept waiting. Where there is no animation support (the unit
   * tests), it resolves at once. It waits for the animations of the dimmed page and of the sheet, and for no others: inside the drawer there
   * can be animations that never end (a spinner, a skeleton), and a cap on the wait is the second line of defence.
   */
  private async playExit(): Promise<void> {
    const scrim = this.scrim().nativeElement;
    scrim.setAttribute('data-closing', '');
    if (typeof scrim.getAnimations !== 'function') {
      return;
    }

    scrim.getBoundingClientRect(); // forces the style the exit animation starts from
    const exits = [scrim, scrim.querySelector<HTMLElement>('.panel')]
      .flatMap((element) => element?.getAnimations() ?? [])
      .filter((animation) => animation.effect?.getComputedTiming().iterations !== Infinity);

    let timer: ReturnType<typeof setTimeout> | undefined;
    await Promise.race([Promise.allSettled(exits.map((animation) => animation.finished)), new Promise((resolve) => (timer = setTimeout(resolve, MAX_DRAWER_EXIT_WAIT_MS)))]);
    clearTimeout(timer);
  }
}
