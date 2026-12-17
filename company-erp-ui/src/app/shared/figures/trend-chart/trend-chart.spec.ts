import { Component, signal } from '@angular/core';
import { TestBed } from '@angular/core/testing';
import { expectNoAxeViolations } from '../../../../testing/axe';
import { textOf } from '../../../../testing/dom';
import { TrendChart, roundScale, type TrendSeries } from './trend-chart';

const DAYS = ['14 Dec', '15 Dec', '16 Dec', '17 Dec'];
const LISTS: readonly TrendSeries[] = [
  { label: 'Suppliers', tone: 'primary', values: [0, 920, 8063, 8063] },
  { label: 'Items', tone: 'accent', values: [0, 9, 1310, 1331] },
  { label: 'Customers', tone: 'secondary', values: [0, 84, 84, 84] },
];

@Component({
  imports: [TrendChart],
  template: '<erp-trend-chart [label]="label()" [points]="points()" [series]="series()" totalLabel="All" />',
})
class Host {
  readonly label = signal('Records over the last 4 days');
  readonly points = signal<readonly string[]>(DAYS);
  readonly series = signal<readonly TrendSeries[]>(LISTS);
}

describe('roundScale', () => {
  it.each([
    [0, 1],
    [-5, 1],
    [1, 1],
    [84, 100],
    [150, 200],
    [240, 250],
    [1331, 2000],
    [9478, 10000],
    [10000, 10000],
    [10001, 20000],
  ])('ends the scale for %i on %i', (value, top) => {
    expect(roundScale(value)).toBe(top);
  });
});

describe('TrendChart', () => {
  function render() {
    const fixture = TestBed.createComponent(Host);
    fixture.detectChanges();
    const element = fixture.nativeElement as HTMLElement;
    return { fixture, host: fixture.componentInstance, element };
  }

  it('is a table for a screen reader: a row for every point, a column for every series, named by what it shows', () => {
    const { element } = render();
    const table = element.querySelector('table') as HTMLTableElement;

    expect(textOf(table.querySelector('caption')!)).toBe('Records over the last 4 days');
    expect([...table.querySelectorAll('thead th')].map((cell) => textOf(cell))).toEqual(['Suppliers', 'Items', 'Customers']);
    expect([...table.querySelectorAll('tbody tr')].map((row) => [...row.children].map((cell) => textOf(cell)).join(' | '))).toEqual([
      '14 Dec | 0 | 0 | 0',
      '15 Dec | 920 | 9 | 84',
      '16 Dec | 8,063 | 1,310 | 84',
      '17 Dec | 8,063 | 1,331 | 84',
    ]);
    expect([...table.querySelectorAll('tbody th')].every((cell) => cell.getAttribute('scope') === 'row')).toBe(true);
  });

  it('hides the drawing, its scale and its key from a screen reader: the table says it all', () => {
    const { element } = render();

    expect(element.querySelector('.frame')?.getAttribute('aria-hidden')).toBe('true');
    expect(element.querySelector('.legend')?.getAttribute('aria-hidden')).toBe('true');
  });

  it('names each series above the drawing with what it stands at now', () => {
    const { element } = render();

    expect([...element.querySelectorAll('.key')].map((key) => textOf(key))).toEqual(['Suppliers 8,063', 'Items 1,331', 'Customers 84']);
    expect([...element.querySelectorAll('.key .swatch')].map((swatch) => swatch.getAttribute('data-tone'))).toEqual(['primary', 'accent', 'secondary']);
  });

  it('has one scale, from nothing to a round figure above the largest total', () => {
    const { element } = render();

    // 8,063 + 1,331 + 84 = 9,478: the scale ends on 10,000.
    expect([...element.querySelectorAll('.tick')].map((tick) => textOf(tick))).toEqual(['10K', '5K', '0']);
  });

  it('stacks the series: a band and a line for each, the top line where they add up to', () => {
    const { element } = render();
    const edges = [...element.querySelectorAll('.edge')].map((edge) => edge.getAttribute('d'));

    expect(element.querySelectorAll('.area').length).toBe(3);
    // The scale is 10,000 on a drawing 40 high: 9,478 at the last point is 37.91 up, so 2.09 from the top.
    expect(edges[2]?.endsWith('L100.00,2.09')).toBe(true);
    // The first series stands on the baseline: 8,063 is 32.25 up, so 7.75 from the top.
    expect(edges[0]).toBe('M0.00,40.00 L33.33,36.32 L66.67,7.75 L100.00,7.75');
  });

  it('writes the first, the middle and the last point under the drawing', () => {
    const { element } = render();

    expect([...element.querySelectorAll('.mark')].map((mark) => textOf(mark))).toEqual(['14 Dec', '15 Dec', '17 Dec']);
  });

  it('has a strip over every point for the pointer, which hears every figure there and what they add up to', () => {
    const { element } = render();

    expect(element.querySelectorAll('.strip').length).toBe(4);
  });

  it('draws nothing of a series that has not a figure for every point, nor of fewer than two points', () => {
    const { fixture, host, element } = render();

    host.series.set([LISTS[0], { label: 'Items', tone: 'accent', values: [1, 2] }]);
    fixture.detectChanges();
    expect([...element.querySelectorAll('.key')].map((key) => textOf(key))).toEqual(['Suppliers 8,063']);

    host.points.set(['17 Dec']);
    host.series.set([{ label: 'Suppliers', tone: 'primary', values: [8063] }]);
    fixture.detectChanges();
    expect(element.querySelectorAll('.area').length).toBe(0);
  });

  it('has no accessibility violations', async () => {
    const { element } = render();

    await expectNoAxeViolations(element);
  });
});
