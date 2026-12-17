import { Component, signal } from '@angular/core';
import { TestBed } from '@angular/core/testing';
import { expectNoAxeViolations } from '../../../../testing/axe';
import { textOf } from '../../../../testing/dom';
import { Meter } from './meter';

@Component({
  imports: [Meter],
  template: `
    <erp-meter [label]="label()" [value]="value()" [max]="max()" [figure]="figure()" />
    <erp-meter label="Items that name a manufacturer" [value]="3" [max]="4" figure="3 of 4 (75%)" />
  `,
})
class Host {
  readonly label = signal('Items that name a supplier');
  readonly value = signal(1184);
  readonly max = signal(1331);
  readonly figure = signal('1,184 of 1,331 (89%)');
}

describe('Meter', () => {
  function render() {
    const fixture = TestBed.createComponent(Host);
    fixture.detectChanges();
    const element = fixture.nativeElement as HTMLElement;
    const first = element.querySelector('erp-meter') as HTMLElement;
    return {
      fixture,
      host: fixture.componentInstance,
      element,
      first,
      track: () => first.querySelector('.track') as HTMLElement,
      width: () => first.querySelector<HTMLElement>('.fill')?.style.inlineSize ?? null,
    };
  }

  it('says what is measured and the measure in words', () => {
    const { first } = render();

    expect(textOf(first)).toBe('Items that name a supplier 1,184 of 1,331 (89%)');
  });

  it('is a meter for a screen reader, named by its label, whose value is the words', () => {
    const { first, track } = render();

    expect(track().getAttribute('role')).toBe('meter');
    expect(textOf(document.getElementById(track().getAttribute('aria-labelledby')!)!)).toBe('Items that name a supplier');
    expect(first.querySelector('.label')?.id).toBe(track().getAttribute('aria-labelledby'));
    expect([track().getAttribute('aria-valuemin'), track().getAttribute('aria-valuenow'), track().getAttribute('aria-valuemax')]).toEqual(['0', '1184', '1331']);
    expect(track().getAttribute('aria-valuetext')).toBe('1,184 of 1,331 (89%)');
  });

  it('gives two meters on one page two names', () => {
    const { element } = render();
    const ids = [...element.querySelectorAll('.label')].map((label) => label.id);

    expect(new Set(ids).size).toBe(2);
  });

  it('fills as much of the track as the value is of the whole', () => {
    const { fixture, host, width } = render();

    host.value.set(1);
    host.max.set(4);
    fixture.detectChanges();

    expect(width()).toBe('25%');
  });

  it('draws nothing for nothing, never past the end, and nothing of a whole that is nothing', () => {
    const { fixture, host, width, track } = render();

    host.value.set(0);
    fixture.detectChanges();
    expect(width()).toBeNull();

    host.value.set(9999);
    fixture.detectChanges();
    expect(width()).toBe('100%');
    expect(track().getAttribute('aria-valuenow')).toBe('1331');

    host.max.set(0);
    fixture.detectChanges();
    expect(width()).toBeNull();
    expect([track().getAttribute('aria-valuenow'), track().getAttribute('aria-valuemax')]).toEqual(['0', '0']);
  });

  it('has no accessibility violations', async () => {
    const { element } = render();

    await expectNoAxeViolations(element);
  });

  describe('as a ring', () => {
    @Component({
      imports: [Meter],
      template: '<erp-meter shape="ring" tone="accent" emphasis="89%" label="Items that name a supplier" [value]="value()" [max]="1331" figure="1,184 of 1,331" />',
    })
    class Ring {
      readonly value = signal(1184);
    }

    function ring() {
      const fixture = TestBed.createComponent(Ring);
      fixture.detectChanges();
      const element = fixture.nativeElement as HTMLElement;
      return { fixture, element, dial: () => element.querySelector('.dial') as HTMLElement, sweep: () => element.querySelector('.sweep') };
    }

    it('is the same meter bent into a circle: named by its label, its value the words', () => {
      const { element, dial } = ring();

      expect(element.querySelector('.track')).toBeNull();
      expect(dial().getAttribute('role')).toBe('meter');
      expect(textOf(document.getElementById(dial().getAttribute('aria-labelledby')!)!)).toBe('Items that name a supplier');
      expect([dial().getAttribute('aria-valuenow'), dial().getAttribute('aria-valuemax'), dial().getAttribute('aria-valuetext')]).toEqual(['1184', '1331', '1,184 of 1,331']);
    });

    it('says the short figure in its middle, and the measure in words under it', () => {
      const { element } = ring();

      expect(textOf(element.querySelector('.emphasis')!)).toBe('89%');
      expect(textOf(element.querySelector('.head')!)).toBe('Items that name a supplier 1,184 of 1,331');
    });

    it('sweeps as far round as the value is of the whole, and not at all for nothing', () => {
      const { fixture, sweep } = ring();
      const [drawn, rest] = (sweep()?.getAttribute('stroke-dasharray') ?? '').split(' ').map(Number);
      expect(drawn).toBeCloseTo(88.96, 1);
      expect(drawn + rest).toBeCloseTo(100);

      fixture.componentInstance.value.set(0);
      fixture.detectChanges();
      expect(sweep()).toBeNull();
    });

    it('can be told from the meter beside it by its tone', () => {
      const { element } = ring();

      expect(element.querySelector('erp-meter')?.getAttribute('data-tone')).toBe('accent');
    });

    it('has no accessibility violations', async () => {
      const { element } = ring();

      await expectNoAxeViolations(element);
    });
  });
});
