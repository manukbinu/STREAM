import { Directionality } from '@angular/cdk/bidi';
import { NgTemplateOutlet } from '@angular/common';
import {
  Component,
  DOCUMENT,
  DestroyRef,
  Directive,
  ElementRef,
  TemplateRef,
  computed,
  contentChildren,
  effect,
  inject,
  input,
  numberAttribute,
  signal,
  viewChildren,
} from '@angular/core';
import { IconButton } from '../../components/button/icon-button';
import { fillText } from '../../data/format';
import { UI_TEXT } from '../../ui-text';

/** One slide of an `erp-carousel`. The value is what the slide is called ("Procurement"). */
@Directive({ selector: 'ng-template[erpCarouselSlide]' })
export class CarouselSlide {
  readonly name = input.required<string>({ alias: 'erpCarouselSlide' });
  readonly template = inject<TemplateRef<unknown>>(TemplateRef);
}

const REDUCED_MOTION = '(prefers-reduced-motion: reduce)';
/** How far a finger has to travel across the slides, in pixels, to turn one. */
const SWIPE = 40;
const INTERVAL = 6000;

/**
 * A few slides that take turns, one at a time: what a product can do, on a page that has nothing else to ask of the reader.
 *
 * ```html
 * <erp-carousel label="Product highlights">
 *   <ng-template erpCarouselSlide="Procurement">...</ng-template>
 *   <ng-template erpCarouselSlide="HR">...</ng-template>
 * </erp-carousel>
 * ```
 *
 *  - **It turns** every six seconds (`interval`), and waits while the pointer is over it or the keyboard is in it. The button beside the bars stops it for
 *    good (WCAG 2.2.2), and pressing it again starts it at once. A person who asked their device for less motion sees nothing turn by itself.
 *  - **Choosing a slide:** a bar for each slide, the arrow keys (mirrored in a right-to-left page), Home and End, and a swipe on a touch screen.
 *  - **What a screen reader hears:** a carousel with a name, each slide with its place ("2 of 3: HR"), and the new slide read out only while nothing turns
 *    by itself, so it does not talk over the person.
 *
 * Every slide is in the same place, so the carousel is as tall as its tallest and nothing around it moves.
 */
@Component({
  selector: 'erp-carousel',
  imports: [IconButton, NgTemplateOutlet],
  templateUrl: './carousel.html',
  styleUrl: './carousel.scss',
  host: {
    role: 'region',
    'aria-roledescription': 'carousel',
    '[attr.aria-label]': 'label()',
    '[style.--_interval]': "interval() + 'ms'",
    '(mouseenter)': 'hovered.set(true)',
    '(mouseleave)': 'hovered.set(false)',
    '(focusin)': 'focused.set(true)',
    '(focusout)': 'onFocusOut($event)',
    '(keydown)': 'onKeydown($event)',
  },
})
export class Carousel {
  protected readonly text = inject(UI_TEXT);
  private readonly direction = inject(Directionality);
  private readonly element = inject<ElementRef<HTMLElement>>(ElementRef).nativeElement;

  /** The carousel's accessible name. */
  readonly label = input.required<string>();
  /** How long a slide stays before the next one, in milliseconds. */
  readonly interval = input(INTERVAL, { transform: (value: unknown) => numberAttribute(value, INTERVAL) });

  protected readonly slides = contentChildren(CarouselSlide);
  private readonly indicators = viewChildren<ElementRef<HTMLButtonElement>>('indicator');

  private readonly chosen = signal(0);
  protected readonly active = computed(() => Math.min(this.chosen(), Math.max(0, this.slides().length - 1)));
  /** The person pressed Pause. */
  protected readonly stopped = signal(false);
  protected readonly hovered = signal(false);
  protected readonly focused = signal(false);
  /** The person asked their device for less motion. */
  protected readonly still = signal(false);
  protected readonly rotating = computed(() => !this.still() && !this.stopped() && !this.hovered() && !this.focused() && this.slides().length > 1);

  private swipeFrom: number | null = null;

  constructor() {
    this.watchReducedMotion();

    // One wait per slide: it starts again whenever the slide changes, and is dropped when the carousel stops turning.
    effect((onCleanup) => {
      const current = this.active();
      if (!this.rotating()) {
        return;
      }

      const timer = setTimeout(() => this.show(current + 1), this.interval());
      onCleanup(() => clearTimeout(timer));
    });
  }

  protected show(index: number): void {
    const count = this.slides().length;
    if (count > 0) {
      this.chosen.set(((index % count) + count) % count);
    }
  }

  protected position(index: number, name: string): string {
    return fillText(this.text.carouselSlide, { index: index + 1, count: this.slides().length, name });
  }

  protected toggleRotation(): void {
    const play = this.stopped();
    this.stopped.set(!play);
    if (play) {
      // Asking for it to play means now, although the pointer and the keyboard are still on the button that asked.
      this.hovered.set(false);
      this.focused.set(false);
    }
  }

  protected onFocusOut(event: FocusEvent): void {
    if (!this.element.contains(event.relatedTarget as Node | null)) {
      this.focused.set(false);
    }
  }

  protected onKeydown(event: KeyboardEvent): void {
    if (event.altKey || event.ctrlKey || event.metaKey) {
      return;
    }

    const forwards = this.direction.value === 'rtl' ? 'ArrowLeft' : 'ArrowRight';
    const backwards = this.direction.value === 'rtl' ? 'ArrowRight' : 'ArrowLeft';
    let target: number;
    if (event.key === forwards) {
      target = this.active() + 1;
    } else if (event.key === backwards) {
      target = this.active() - 1;
    } else if (event.key === 'Home') {
      target = 0;
    } else if (event.key === 'End') {
      target = this.slides().length - 1;
    } else {
      return;
    }

    event.preventDefault();
    const onIndicator = this.indicators().some((indicator) => indicator.nativeElement === event.target);
    this.show(target);
    if (onIndicator) {
      this.indicators()[this.active()]?.nativeElement.focus();
    }
  }

  protected onPointerDown(event: PointerEvent): void {
    // A mouse drag selects text; only a finger or a pen swipes.
    this.swipeFrom = event.pointerType === 'mouse' ? null : event.clientX;
  }

  protected onPointerUp(event: PointerEvent): void {
    const from = this.swipeFrom;
    this.swipeFrom = null;
    if (from === null || Math.abs(event.clientX - from) < SWIPE) {
      return;
    }

    const towardsStart = this.direction.value === 'rtl' ? event.clientX > from : event.clientX < from;
    this.show(this.active() + (towardsStart ? 1 : -1));
  }

  protected onPointerCancel(): void {
    this.swipeFrom = null;
  }

  private watchReducedMotion(): void {
    const query = inject(DOCUMENT).defaultView?.matchMedia?.(REDUCED_MOTION);
    if (!query) {
      return;
    }

    this.still.set(query.matches);
    const onChange = (event: MediaQueryListEvent) => this.still.set(event.matches);
    query.addEventListener('change', onChange);
    inject(DestroyRef).onDestroy(() => query.removeEventListener('change', onChange));
  }
}
