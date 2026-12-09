import { NgComponentOutlet, NgTemplateOutlet } from '@angular/common';
import { Component, DestroyRef, ElementRef, Injector, Type, afterNextRender, computed, inject, signal, viewChild } from '@angular/core';
import { DIALOG_DATA } from '@angular/cdk/dialog';
import { IconButton } from '../components/button/icon-button';
import { UI_TEXT } from '../ui-text';
import { firstField, firstFocusable, focusTargetWithin } from './modal-focus';
import { ModalRef, ModalRefImpl } from './modal-ref';
import { ModalSizing } from './modal-sizing';

/** The longest a modal waits for its exit animation. Whatever happens to the animation, a modal that was told to close does. */
export const MAX_EXIT_WAIT_MS = 600;

/** What ModalService gives the shell when it opens it. */
export interface ModalPayload {
  readonly ref: ModalRefImpl;
  readonly component: Type<unknown>;
  readonly sizing: ModalSizing;
  readonly parent: Injector | null;
}

/**
 * The shell every modal shares: the glass panel with its header, a body that scrolls, and a footer that stays in view. The CDK
 * dialog creates it; the component the feature supplied is created inside the body, and finds what it needs with `injectModal()`.
 * It is not exported: a feature never builds a dialog, it asks ModalService for one.
 */
@Component({
  selector: 'erp-modal',
  imports: [NgComponentOutlet, NgTemplateOutlet, IconButton],
  templateUrl: './modal.html',
  styleUrl: './modal.scss',
  host: { '[attr.inert]': 'ref.covered() ? "" : null' },
})
export class Modal {
  private readonly payload = inject<ModalPayload>(DIALOG_DATA);
  private readonly destroyRef = inject(DestroyRef);

  protected readonly text = inject(UI_TEXT);
  protected readonly ref = this.payload.ref;
  protected readonly component = this.payload.component;
  /** What the content component is created from: the modal's own handle and sizing, on top of the opener's injector. */
  protected readonly injector = Injector.create({
    providers: [
      { provide: ModalRef, useValue: this.ref },
      { provide: ModalSizing, useValue: this.payload.sizing },
    ],
    parent: this.payload.parent ?? inject(Injector),
  });

  private readonly scrim = viewChild.required<ElementRef<HTMLElement>>('scrim');
  private readonly body = viewChild.required<ElementRef<HTMLElement>>('body');

  /** The width token of the size in force. A full-screen modal is not sized by a token: it fills the window. */
  protected readonly width = computed(() => (this.ref.size() === 'fullscreen' ? '100%' : `var(--erp-modal-width-${this.ref.size()})`));

  protected readonly moreAbove = signal(false);
  protected readonly moreBelow = signal(false);
  private pressedOnScrim = false;

  constructor() {
    this.ref.setExit(() => this.playExit());

    afterNextRender(() => {
      // The content has rendered once, so everything in it has said what it weighs: the size is now decided for good.
      this.payload.sizing.freeze();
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

  /** A click only counts if it started and ended on the dimmed page: dragging out of the panel while selecting text must not close it. */
  protected scrimPressed(event: PointerEvent): void {
    this.pressedOnScrim = event.target === event.currentTarget;
  }

  protected scrimClicked(event: MouseEvent): void {
    const direct = this.pressedOnScrim && event.target === event.currentTarget;
    this.pressedOnScrim = false;
    if (direct && this.ref.closesOnBackdrop) {
      void this.ref.requestClose();
    }
  }

  /**
   * What gets focus: what the content marked (`erpModalAutofocus`); else, in a form, its first field; else the first thing in the
   * footer. When there is nothing, the CDK has already focused the dialog itself. Focus returns to what had it when it closes.
   */
  private focusInitial(): void {
    const scrim = this.scrim().nativeElement;
    const marked = scrim.querySelector<HTMLElement>('[data-erp-modal-autofocus]');
    const footer = scrim.querySelector<HTMLElement>('.footer');
    const field = this.ref.mode === 'view' ? null : firstField(this.body().nativeElement);

    const target =
      (marked && focusTargetWithin(marked)) ??
      field ??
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
   * Plays the exit animation and resolves when it is over. Asking the browser what is running (instead of guessing a duration)
   * means a person who asked for reduced motion, whose animations last no time, is not kept waiting. Where there is no animation
   * support (the unit tests), it resolves at once.
   *
   * It waits for the animations of the dimmed page and of the panel, and for no others: inside the modal there can be animations
   * that never end (a spinner on a button that is still loading, a skeleton), and waiting for those would keep the modal open
   * for ever. A cap on the wait is the second line of defence.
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

    await Promise.race([
      Promise.allSettled(exits.map((animation) => animation.finished)),
      new Promise((resolve) => setTimeout(resolve, MAX_EXIT_WAIT_MS)),
    ]);
  }
}
