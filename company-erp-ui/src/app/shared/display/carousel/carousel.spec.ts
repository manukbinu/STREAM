import { Directionality } from '@angular/cdk/bidi';
import { Component, signal } from '@angular/core';
import { TestBed, type ComponentFixture } from '@angular/core/testing';
import { EMPTY } from 'rxjs';
import { afterEach, beforeEach, vi } from 'vitest';
import { expectNoAxeViolations } from '../../../../testing/axe';
import { Carousel, CarouselSlide } from './carousel';

@Component({
  imports: [Carousel, CarouselSlide],
  template: `
    <erp-carousel label="Highlights" [interval]="interval()">
      <ng-template erpCarouselSlide="Procurement"><p>Buy</p></ng-template>
      <ng-template erpCarouselSlide="HR"><p>People</p></ng-template>
      <ng-template erpCarouselSlide="Finance"><p>Money</p></ng-template>
    </erp-carousel>
  `,
})
class Host {
  readonly interval = signal(6000);
}

describe('Carousel', () => {
  beforeEach(() => vi.useFakeTimers());
  afterEach(() => {
    vi.useRealTimers();
    Reflect.deleteProperty(window, 'matchMedia');
  });

  function render(options: { rtl?: boolean } = {}) {
    if (options.rtl) {
      TestBed.configureTestingModule({ providers: [{ provide: Directionality, useValue: { value: 'rtl', change: EMPTY } }] });
    }
    const fixture = TestBed.createComponent(Host);
    fixture.detectChanges();
    const element = fixture.nativeElement as HTMLElement;
    const carousel = element.querySelector('erp-carousel') as HTMLElement;
    const slides = () => [...element.querySelectorAll<HTMLElement>('.slide')];
    const shown = () => slides().find((slide) => slide.hasAttribute('data-active'))?.textContent?.trim();
    const indicators = () => [...element.querySelectorAll<HTMLButtonElement>('.indicator')];
    const button = (name: string) => element.querySelector<HTMLButtonElement>(`button[aria-label="${name}"]`);
    return { fixture, element, carousel, slides, shown, indicators, button };
  }

  /** Lets `milliseconds` pass, and draws what changed. */
  function wait(fixture: ComponentFixture<unknown>, milliseconds = 6000): void {
    vi.advanceTimersByTime(milliseconds);
    fixture.detectChanges();
  }

  const key = (target: HTMLElement, name: string) => target.dispatchEvent(new KeyboardEvent('keydown', { key: name, bubbles: true }));

  const finger = (target: Element, type: string, x: number) => target.dispatchEvent(new MouseEvent(type, { clientX: x, bubbles: true }));

  it('is a named carousel that shows one slide, and keeps the others out of reach', () => {
    const { carousel, slides, shown } = render();

    expect(carousel.getAttribute('role')).toBe('region');
    expect(carousel.getAttribute('aria-roledescription')).toBe('carousel');
    expect(carousel.getAttribute('aria-label')).toBe('Highlights');
    expect(shown()).toBe('Buy');
    expect(slides().map((slide) => slide.getAttribute('aria-label'))).toEqual(['1 of 3: Procurement', '2 of 3: HR', '3 of 3: Finance']);
    expect(slides().map((slide) => slide.getAttribute('aria-roledescription'))).toEqual(['slide', 'slide', 'slide']);
    expect(slides().map((slide) => slide.hasAttribute('inert'))).toEqual([false, true, true]);
    expect(slides().map((slide) => slide.getAttribute('aria-hidden'))).toEqual([null, 'true', 'true']);
  });

  it('turns to the next slide every six seconds, and starts over after the last', () => {
    const { fixture, shown } = render();

    wait(fixture, 5999);
    expect(shown()).toBe('Buy');
    wait(fixture, 1);
    expect(shown()).toBe('People');
    wait(fixture);
    expect(shown()).toBe('Money');
    wait(fixture);
    expect(shown()).toBe('Buy');
  });

  it('waits while the pointer is over it, and carries on when it leaves', () => {
    const { fixture, carousel, shown } = render();

    carousel.dispatchEvent(new MouseEvent('mouseenter'));
    fixture.detectChanges();
    wait(fixture, 20_000);
    expect(shown()).toBe('Buy');

    carousel.dispatchEvent(new MouseEvent('mouseleave'));
    fixture.detectChanges();
    wait(fixture);
    expect(shown()).toBe('People');
  });

  it('waits while the keyboard is in it, and carries on when it leaves', () => {
    const { fixture, indicators, shown } = render();
    const first = indicators()[0];

    first.dispatchEvent(new FocusEvent('focusin', { bubbles: true }));
    fixture.detectChanges();
    wait(fixture, 20_000);
    expect(shown()).toBe('Buy');

    first.dispatchEvent(new FocusEvent('focusout', { bubbles: true, relatedTarget: document.body }));
    fixture.detectChanges();
    wait(fixture);
    expect(shown()).toBe('People');
  });

  it('can be stopped, and starts again at once when asked, although the keyboard is on the button', () => {
    const { fixture, button, shown } = render();

    button('Pause the slides')!.dispatchEvent(new FocusEvent('focusin', { bubbles: true }));
    button('Pause the slides')!.click();
    fixture.detectChanges();
    wait(fixture, 20_000);
    expect(shown()).toBe('Buy');

    button('Play the slides')!.click();
    fixture.detectChanges();
    wait(fixture);
    expect(shown()).toBe('People');
  });

  it('shows the slide whose bar is pressed, and says which one is current', () => {
    const { fixture, indicators, shown } = render();

    indicators()[2].click();
    fixture.detectChanges();

    expect(shown()).toBe('Money');
    expect(indicators().map((indicator) => indicator.getAttribute('aria-current'))).toEqual([null, null, 'true']);
  });

  it('moves with the arrow keys, Home and End, and takes the keyboard along from bar to bar', () => {
    const { fixture, carousel, indicators, shown } = render();
    document.body.appendChild(fixture.nativeElement);
    const press = (target: HTMLElement, name: string) => {
      key(target, name);
      fixture.detectChanges();
    };

    press(carousel, 'ArrowRight');
    expect(shown()).toBe('People');
    press(carousel, 'ArrowLeft');
    press(carousel, 'ArrowLeft');
    expect(shown()).toBe('Money');
    press(carousel, 'Home');
    expect(shown()).toBe('Buy');
    press(carousel, 'End');
    expect(shown()).toBe('Money');

    indicators()[2].focus();
    press(indicators()[2], 'ArrowRight');
    expect(shown()).toBe('Buy');
    expect(document.activeElement).toBe(indicators()[0]);
    fixture.nativeElement.remove();
  });

  it('turns when a finger swipes across it, and not on a tap', () => {
    const { fixture, element, shown } = render();
    const viewport = element.querySelector('.viewport')!;
    const swipe = (from: number, to: number) => {
      finger(viewport, 'pointerdown', from);
      finger(viewport, 'pointerup', to);
      fixture.detectChanges();
    };

    swipe(200, 190);
    expect(shown()).toBe('Buy');
    swipe(200, 100);
    expect(shown()).toBe('People');
    swipe(100, 200);
    expect(shown()).toBe('Buy');
  });

  it('is mirrored in a right-to-left page: the left arrow and a swipe to the right go forward', () => {
    const { fixture, element, carousel, shown } = render({ rtl: true });

    key(carousel, 'ArrowLeft');
    fixture.detectChanges();
    expect(shown()).toBe('People');

    const viewport = element.querySelector('.viewport')!;
    finger(viewport, 'pointerdown', 100);
    finger(viewport, 'pointerup', 200);
    fixture.detectChanges();
    expect(shown()).toBe('Money');
  });

  it('reads a new slide out only while nothing turns by itself', () => {
    const { fixture, carousel, element } = render();
    const live = () => element.querySelector('.viewport')!.getAttribute('aria-live');

    expect(live()).toBe('off');

    carousel.dispatchEvent(new MouseEvent('mouseenter'));
    fixture.detectChanges();
    expect(live()).toBe('polite');
  });

  it('turns nothing by itself for a person who asked for less motion, and offers no button to stop it', () => {
    Object.defineProperty(window, 'matchMedia', {
      configurable: true,
      value: () => ({ matches: true, addEventListener: () => undefined, removeEventListener: () => undefined }),
    });
    const { fixture, button, shown, element, indicators } = render();

    wait(fixture, 60_000);

    expect(shown()).toBe('Buy');
    expect(button('Pause the slides')).toBeNull();
    expect(element.querySelector('.viewport')!.getAttribute('aria-live')).toBe('polite');

    indicators()[1].click();
    fixture.detectChanges();
    expect(shown()).toBe('People');
  });

  it('has nothing an accessibility check can fault', async () => {
    const { element } = render();
    vi.useRealTimers();

    await expectNoAxeViolations(element);
  });
});
