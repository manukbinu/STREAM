import { Component, signal } from '@angular/core';
import { TestBed } from '@angular/core/testing';
import { provideRouter } from '@angular/router';
import { expectNoAxeViolations } from '../../../../testing/axe';
import { textOf } from '../../../../testing/dom';
import { DonutChart, type DonutSegment } from './donut-chart';

const CATEGORIES: readonly DonutSegment[] = [
  { label: 'Manufacturer', value: 6000, tone: 'primary', description: '75% of the suppliers', route: '/operations/suppliers', queryParams: { supplierCategoryId: 9 } },
  { label: 'Stockist', value: 1500, tone: 'accent' },
  { label: 'No category', value: 500, tone: 'muted' },
];

@Component({
  imports: [DonutChart],
  template: '<erp-donut-chart [label]="label()" [segments]="segments()" [figure]="figure()" [caption]="caption()" [unit]="unit()" [total]="total()" [stacked]="stacked()" />',
})
class Host {
  readonly label = signal('Suppliers by category');
  readonly segments = signal<readonly DonutSegment[]>(CATEGORIES);
  readonly figure = signal<string | undefined>('8,000');
  readonly caption = signal<string | undefined>('suppliers');
  readonly unit = signal<string | undefined>('suppliers');
  readonly total = signal<number | undefined>(undefined);
  readonly stacked = signal(false);
}

describe('DonutChart', () => {
  beforeEach(() => {
    TestBed.configureTestingModule({ providers: [provideRouter([])] });
  });

  function render() {
    const fixture = TestBed.createComponent(Host);
    fixture.detectChanges();
    const element = fixture.nativeElement as HTMLElement;
    return {
      fixture,
      host: fixture.componentInstance,
      element,
      rows: () => [...element.querySelectorAll<HTMLElement>('.legend .row')],
      arcs: () => [...element.querySelectorAll<SVGCircleElement>('.arc')],
      lengths: () => [...element.querySelectorAll<SVGCircleElement>('.arc')].map((arc) => Number((arc.getAttribute('stroke-dasharray') ?? '').split(' ')[0])),
    };
  }

  it('says every part in a list a screen reader can count, named by what the whole is: its name, its figure and its share', () => {
    const { element, rows } = render();
    const list = element.querySelector('ul.legend') as HTMLElement;

    expect(list.getAttribute('aria-label')).toBe('Suppliers by category');
    expect(rows().map(textOf)).toEqual(['Manufacturer 6,000 suppliers 75%', 'Stockist 1,500 suppliers 19%', 'No category 500 suppliers 6%']);
  });

  it('says the whole in the middle of the ring', () => {
    const { element } = render();

    expect(textOf(element.querySelector('.centre')!)).toBe('8,000 suppliers');
  });

  it('draws a part of the ring for each part, as long as its share, in its own tone, with room between them', () => {
    const { arcs, lengths } = render();

    expect(arcs().map((arc) => arc.getAttribute('data-tone'))).toEqual(['primary', 'accent', 'muted']);
    // 75%, 18.75% and 6.25% of the way round, each less the room it gives up.
    expect(lengths().map((length) => Math.round(length * 100) / 100)).toEqual([73.8, 17.55, 5.05]);
    expect(lengths().reduce((sum, length) => sum + length, 0)).toBeLessThan(100);
  });

  it('starts each part where the one before it ended', () => {
    const { arcs } = render();
    const offsets = arcs().map((arc) => -Number(arc.getAttribute('stroke-dashoffset')));

    expect(offsets[0]).toBeCloseTo(0.6);
    expect(offsets[1]).toBeCloseTo(75.6);
    expect(offsets[2]).toBeCloseTo(94.35);
  });

  it('closes the ring when one part is the whole, and draws nothing for a part that is nothing', () => {
    const { fixture, host, arcs, lengths, rows } = render();

    host.segments.set([
      { label: 'Manufacturer', value: 40, tone: 'primary' },
      { label: 'Stockist', value: 0, tone: 'accent' },
    ]);
    fixture.detectChanges();

    expect(arcs().length).toBe(1);
    expect(lengths()).toEqual([100]);
    expect(rows().map(textOf)).toEqual(['Manufacturer 40 suppliers 100%', 'Stockist 0 suppliers 0%']);
  });

  it('leaves the rest of the ring empty when the whole is more than the parts add up to', () => {
    const { fixture, host, lengths, rows } = render();

    host.segments.set([{ label: 'Named', value: 25, tone: 'primary' }]);
    host.total.set(100);
    fixture.detectChanges();

    expect(lengths()[0]).toBeCloseTo(23.8);
    expect(textOf(rows()[0])).toBe('Named 25 suppliers 25%');
  });

  it('draws no ring of a whole that is nothing', () => {
    const { fixture, host, arcs } = render();

    host.segments.set([{ label: 'Manufacturer', value: 0, tone: 'primary' }]);
    fixture.detectChanges();

    expect(arcs().length).toBe(0);
  });

  it('hides the drawing from a screen reader: the list is the chart', () => {
    const { element } = render();

    expect(element.querySelector('svg')?.getAttribute('aria-hidden')).toBe('true');
    expect([...element.querySelectorAll('.swatch')].every((swatch) => swatch.getAttribute('aria-hidden') === 'true')).toBe(true);
  });

  it('makes a part with somewhere to go a link to it, with its sentence as a description', () => {
    const { rows } = render();

    expect(rows().map((row) => row.tagName)).toEqual(['A', 'DIV', 'DIV']);
    expect(rows()[0].getAttribute('href')).toBe('/operations/suppliers?supplierCategoryId=9');
    expect(textOf(document.getElementById(rows()[0].getAttribute('aria-describedby')!.split(' ')[0])!)).toBe('75% of the suppliers');
  });

  it('can put the list under the ring, for a narrow card', () => {
    const { fixture, host, element } = render();
    const chart = element.querySelector('erp-donut-chart') as HTMLElement;
    expect(chart.hasAttribute('data-stacked')).toBe(false);

    host.stacked.set(true);
    fixture.detectChanges();

    expect(chart.hasAttribute('data-stacked')).toBe(true);
  });

  it('has no accessibility violations', async () => {
    const { element } = render();

    await expectNoAxeViolations(element);
  });
});
