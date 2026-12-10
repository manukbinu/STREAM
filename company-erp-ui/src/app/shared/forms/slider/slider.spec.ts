import { Directionality } from '@angular/cdk/bidi';
import { Component, signal } from '@angular/core';
import { TestBed } from '@angular/core/testing';
import { FormControl, ReactiveFormsModule, Validators } from '@angular/forms';
import { expectNoAxeViolations } from '../../../../testing/axe';
import { ModalRef } from '../../modal/modal-ref';
import { Slider } from './slider';

@Component({
  imports: [ReactiveFormsModule, Slider],
  template: `
    <erp-slider
      label="Depth"
      [min]="min()"
      [max]="max()"
      [step]="step()"
      [ticks]="ticks()"
      [labels]="labels()"
      [unit]="unit()"
      [valueText]="valueText()"
      [showValue]="showValue()"
      [size]="size()"
      [readonly]="readonly()"
      [hint]="hint()"
      [formControl]="control"
    />
  `,
})
class Host {
  readonly control = new FormControl<number | null>(50);
  readonly min = signal(0);
  readonly max = signal(100);
  readonly step = signal(5);
  readonly ticks = signal(false);
  readonly labels = signal<readonly string[] | undefined>(undefined);
  readonly unit = signal('');
  readonly valueText = signal<((value: number) => string) | undefined>(undefined);
  readonly showValue = signal(true);
  readonly size = signal<'sm' | 'md' | 'lg'>('md');
  readonly readonly = signal(false);
  readonly hint = signal<string | undefined>(undefined);
}

@Component({ imports: [Slider], template: `<erp-slider ariaLabel="Opacity" [min]="0" [max]="1" [step]="0.1" unit="%" [(value)]="opacity" />` })
class PlainHost {
  readonly opacity = signal<number | null>(0.5);
}

describe('Slider', () => {
  function render() {
    const fixture = TestBed.createComponent(Host);
    fixture.detectChanges();
    const element = fixture.nativeElement as HTMLElement;
    const range = () => element.querySelector('input[type="range"]') as HTMLInputElement;
    const press = (key: string, init: KeyboardEventInit = {}) => {
      const event = new KeyboardEvent('keydown', { key, bubbles: true, cancelable: true, ...init });
      range().dispatchEvent(event);
      fixture.detectChanges();
      return event;
    };
    const drag = (to: number) => {
      range().value = String(to);
      range().dispatchEvent(new Event('input', { bubbles: true }));
      fixture.detectChanges();
    };
    return {
      fixture,
      host: fixture.componentInstance,
      element,
      range,
      press,
      drag,
      readout: () => element.querySelector('.readout')?.textContent?.trim(),
      ticks: () => element.querySelectorAll('.tick'),
      words: () => [...element.querySelectorAll('.words span')].map((word) => word.textContent?.trim()),
    };
  }

  describe('the field', () => {
    it('is a range input named by its label, on the scale it was given, holding the value of the form', () => {
      const { range, element } = render();

      expect(range().type).toBe('range');
      expect([range().min, range().max, range().step, range().value]).toEqual(['0', '100', '5', '50']);
      expect(element.querySelector('label')?.htmlFor).toBe(range().id);
    });

    it('follows the form', () => {
      const { fixture, host, range, readout } = render();

      host.control.setValue(80);
      fixture.detectChanges();

      expect(range().value).toBe('80');
      expect(readout()).toBe('80');
    });

    it('starts at the start while there is no value, and commits nothing until it is moved', () => {
      const { fixture, host, range, readout } = render();
      const seen: (number | null)[] = [];
      host.control.valueChanges.subscribe((value) => seen.push(value));

      host.control.setValue(null);
      fixture.detectChanges();

      expect(range().value).toBe('0');
      expect(readout()).toBe('0');
      expect(host.control.value).toBeNull();
      expect(seen).toEqual([null]);
    });

    it('puts a value that is off its steps, or out of its ends, where it can be', () => {
      const { fixture, host, range } = render();

      host.control.setValue(52);
      fixture.detectChanges();
      expect(range().value).toBe('50');

      host.control.setValue(500);
      fixture.detectChanges();
      expect(range().value).toBe('100');
    });

    it('has the ends the right way round, and a step that is a number, whatever it is given', () => {
      const { fixture, host, range } = render();

      host.min.set(10);
      host.max.set(2);
      host.step.set(0);
      fixture.detectChanges();

      expect([range().min, range().max, range().step]).toEqual(['10', '10', '1']);
    });
  });

  describe('what it says', () => {
    it('reads the value out, with its unit, and says it to a screen reader as the value text', () => {
      const { fixture, host, range, readout } = render();

      host.unit.set(' px');
      fixture.detectChanges();

      expect(readout()).toBe('50 px');
      expect(range().getAttribute('aria-valuetext')).toBe('50 px');
    });

    it('writes decimals as the step does, and not as floating point does', () => {
      const { fixture, host, readout } = render();
      host.min.set(0);
      host.max.set(1);
      host.step.set(0.1);
      host.control.setValue(0.3);
      fixture.detectChanges();

      expect(readout()).toBe('0.3');
    });

    it('says what the person wants a screen reader to say, when it is told', () => {
      const { fixture, host, range } = render();

      host.valueText.set((value) => `${value} out of 100 for each of you`);
      fixture.detectChanges();

      expect(range().getAttribute('aria-valuetext')).toBe('50 out of 100 for each of you');
    });

    it('shows no number when it is told not to, and still says it', () => {
      const { fixture, host, range, readout } = render();

      host.showValue.set(false);
      fixture.detectChanges();

      expect(readout()).toBeUndefined();
      expect(range().getAttribute('aria-valuetext')).toBe('50');
    });

    describe('with a word for each step', () => {
      function words() {
        const view = render();
        view.host.min.set(0);
        view.host.max.set(2);
        view.host.step.set(1);
        view.host.labels.set(['Subtle', 'Default', 'Strong']);
        view.host.control.setValue(1);
        view.fixture.detectChanges();
        return view;
      }

      it('shows the words under the track, says the one for the step, and puts a mark at every step', () => {
        const { range, readout, words: shown, ticks } = words();

        expect(shown()).toEqual(['Subtle', 'Default', 'Strong']);
        expect(readout()).toBe('Default');
        expect(range().getAttribute('aria-valuetext')).toBe('Default');
        expect(ticks()).toHaveLength(3);
      });

      it('follows the step', () => {
        const { host, fixture, range, readout } = words();

        host.control.setValue(2);
        fixture.detectChanges();

        expect(readout()).toBe('Strong');
        expect(range().getAttribute('aria-valuetext')).toBe('Strong');
      });

      it('does not count unless there is one for every step', () => {
        const { host, fixture, words: shown, readout } = words();

        host.labels.set(['Subtle', 'Default']);
        fixture.detectChanges();

        expect(shown()).toEqual([]);
        expect(readout()).toBe('1');
      });

      it('takes the value text the screen asked for over its own words', () => {
        const { host, fixture, range } = words();

        host.valueText.set((value) => `step ${value + 1} of 3`);
        fixture.detectChanges();

        expect(range().getAttribute('aria-valuetext')).toBe('step 2 of 3');
      });
    });

    describe('ticks', () => {
      it('has none unless it is asked for them', () => {
        expect(render().ticks()).toHaveLength(0);
      });

      it('has a mark at every step, when it is asked for them', () => {
        const { fixture, host, ticks } = render();

        host.ticks.set(true);
        fixture.detectChanges();

        expect(ticks()).toHaveLength(21);
      });

      it('leaves them out when there would be so many that they run together', () => {
        const { fixture, host, ticks } = render();
        host.step.set(1);

        host.ticks.set(true);
        fixture.detectChanges();

        expect(ticks()).toHaveLength(0);
      });
    });
  });

  describe('dragging', () => {
    it('commits the step the thumb is at, and not the value the browser has between two', () => {
      const { host, drag } = render();

      drag(63);

      expect(host.control.value).toBe(65);
    });

    it('commits nothing when the step is the one it already was', () => {
      const { host, drag } = render();
      const seen: (number | null)[] = [];
      host.control.valueChanges.subscribe((value) => seen.push(value));

      drag(51);

      expect(host.control.value).toBe(50);
      expect(seen).toEqual([]);
    });

    it('is never outside its ends', () => {
      const { host, drag } = render();

      drag(400);
      expect(host.control.value).toBe(100);

      drag(-4);
      expect(host.control.value).toBe(0);
    });

    it('does not move a slider that is switched off or only for reading', () => {
      const { fixture, host, drag, range } = render();
      host.control.disable();
      fixture.detectChanges();

      drag(90);

      expect(host.control.value).toBe(50);
      expect(range().disabled).toBe(true);
    });
  });

  describe('the keyboard', () => {
    it.each([
      ['ArrowRight', 55],
      ['ArrowUp', 55],
      ['ArrowLeft', 45],
      ['ArrowDown', 45],
      ['PageUp', 60],
      ['PageDown', 40],
      ['Home', 0],
      ['End', 100],
    ])('%s takes it to %s', (key, to) => {
      const { host, press, range } = render();

      press(key);

      expect(host.control.value).toBe(to);
      expect(range().value).toBe(String(to));
    });

    it('is not left to the browser: the key does not do its own thing as well', () => {
      const { press } = render();

      expect(press('ArrowRight').defaultPrevented).toBe(true);
      expect(press('PageUp').defaultPrevented).toBe(true);
      expect(press('a').defaultPrevented).toBe(false);
      expect(press('Tab').defaultPrevented).toBe(false);
    });

    it('stops at the ends and does not say it has moved when it has not', () => {
      const { host, press } = render();
      press('End');
      const seen: (number | null)[] = [];
      host.control.valueChanges.subscribe((value) => seen.push(value));

      press('ArrowRight');
      press('PageUp');

      expect(host.control.value).toBe(100);
      expect(seen).toEqual([]);
    });

    it('takes a key with a modifier for the browser or the page, not for itself', () => {
      const { host, press } = render();

      expect(press('ArrowRight', { ctrlKey: true }).defaultPrevented).toBe(false);
      expect(press('Home', { metaKey: true }).defaultPrevented).toBe(false);
      expect(press('End', { altKey: true }).defaultPrevented).toBe(false);
      expect(host.control.value).toBe(50);
    });

    it('goes from the start, with the keys, when it has no value yet', () => {
      const { fixture, host, press } = render();
      host.control.setValue(null);
      fixture.detectChanges();

      press('ArrowRight');

      expect(host.control.value).toBe(5);
    });

    it('goes the other way with Left and Right in a language read from right to left, and not with Up and Down', () => {
      TestBed.resetTestingModule();
      TestBed.configureTestingModule({ providers: [{ provide: Directionality, useValue: { value: 'rtl', change: { subscribe: () => ({ unsubscribe: () => undefined }) }, ngOnDestroy: () => undefined } }] });
      const { host, press } = render();

      press('ArrowRight');
      expect(host.control.value).toBe(45);
      press('ArrowLeft');
      press('ArrowLeft');
      expect(host.control.value).toBe(55);
      press('ArrowUp');
      expect(host.control.value).toBe(60);
    });

    it('moves a slider of decimals by its step, without the drift of floating point', () => {
      const { fixture, host, press } = render();
      host.min.set(0);
      host.max.set(1);
      host.step.set(0.1);
      host.control.setValue(0.2);
      fixture.detectChanges();

      press('ArrowRight');

      expect(host.control.value).toBe(0.3);
    });
  });

  describe('as a form control', () => {
    it('is touched when the person leaves it', () => {
      const { host, range, fixture } = render();
      expect(host.control.touched).toBe(false);

      range().dispatchEvent(new Event('blur'));
      fixture.detectChanges();

      expect(host.control.touched).toBe(true);
    });

    it('says a value is required once it has been left, when the form says so', () => {
      const { fixture, host, range, element } = render();
      host.control.setValue(null);
      host.control.setValidators([Validators.required]);
      host.control.updateValueAndValidity();

      range().dispatchEvent(new Event('blur'));
      fixture.detectChanges();

      expect(element.querySelector('.error')?.textContent?.trim()).toBe('Depth is required.');
      expect(range().getAttribute('aria-invalid')).toBe('true');
      expect(element.querySelector('label')?.textContent).toContain('required');
    });

    it('is switched off by the form', () => {
      const { fixture, host, range, element } = render();

      host.control.disable();
      fixture.detectChanges();

      expect(range().disabled).toBe(true);
      expect(element.querySelector('.slider')?.hasAttribute('data-disabled')).toBe(true);
    });

    it('has the size it is given', () => {
      const { fixture, host, element } = render();

      host.size.set('lg');
      fixture.detectChanges();

      expect(element.querySelector('.slider')?.getAttribute('data-size')).toBe('lg');
    });

    it('shows a hint under it, and ties it to the field', () => {
      const { fixture, host, element, range } = render();

      host.hint.set('How deep the shadows are.');
      fixture.detectChanges();

      expect(element.querySelector('.hint')?.textContent?.trim()).toBe('How deep the shadows are.');
      expect(range().getAttribute('aria-describedby')).toBe(element.querySelector('.hint')?.id);
    });
  });

  describe('read-only', () => {
    it('is the value in words, flat, with no field', () => {
      const { fixture, host, element } = render();
      host.labels.set(undefined);
      host.unit.set('%');
      host.readonly.set(true);
      fixture.detectChanges();

      expect(element.querySelector('input')).toBeNull();
      expect(element.querySelector('.value')?.textContent?.trim()).toBe('50%');
    });

    it('is the same in a modal that shows a record', () => {
      TestBed.resetTestingModule();
      TestBed.configureTestingModule({ providers: [{ provide: ModalRef, useValue: { mode: 'view' } }] });
      const { element } = render();

      expect(element.querySelector('input')).toBeNull();
      expect(element.querySelector('.value')?.textContent?.trim()).toBe('50');
    });
  });

  describe('without a form', () => {
    it('works with [(value)], and writes decimals as its step does', () => {
      const fixture = TestBed.createComponent(PlainHost);
      fixture.detectChanges();
      const element = fixture.nativeElement as HTMLElement;
      const range = element.querySelector('input') as HTMLInputElement;
      expect(range.getAttribute('aria-label')).toBe('Opacity');
      expect(element.querySelector('.readout')?.textContent?.trim()).toBe('0.5%');

      range.dispatchEvent(new KeyboardEvent('keydown', { key: 'ArrowRight', bubbles: true, cancelable: true }));
      fixture.detectChanges();

      expect(fixture.componentInstance.opacity()).toBe(0.6);
      expect(element.querySelector('.readout')?.textContent?.trim()).toBe('0.6%');
    });
  });

  describe('accessibility', () => {
    it('has no violations: plain, with words, with ticks, invalid, switched off, read-only', async () => {
      const { fixture, host, element, range } = render();
      await expectNoAxeViolations(element);

      host.min.set(0);
      host.max.set(2);
      host.step.set(1);
      host.labels.set(['Subtle', 'Default', 'Strong']);
      host.control.setValue(1);
      fixture.detectChanges();
      await expectNoAxeViolations(element);

      host.labels.set(undefined);
      host.ticks.set(true);
      fixture.detectChanges();
      await expectNoAxeViolations(element);

      host.control.setValidators([Validators.required]);
      host.control.setValue(null);
      range().dispatchEvent(new Event('blur'));
      fixture.detectChanges();
      await expectNoAxeViolations(element);

      host.control.disable();
      fixture.detectChanges();
      await expectNoAxeViolations(element);

      host.control.enable();
      host.readonly.set(true);
      fixture.detectChanges();
      await expectNoAxeViolations(element);
    });

    it('is one tab stop, and the field is what has the name and the value', () => {
      const { element, range } = render();

      const stops = [...element.querySelectorAll<HTMLElement>('input, button')].filter((candidate) => candidate.tabIndex >= 0);
      expect(stops).toEqual([range()]);
      expect(range().getAttribute('aria-valuetext')).toBe('50');
    });
  });
});
