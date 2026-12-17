import { TestBed } from '@angular/core/testing';
import { provideRouter } from '@angular/router';
import { expectNoAxeViolations } from '../../../../../testing/axe';
import { KitFiguresSection } from './figures-section';

describe('KitFiguresSection', () => {
  beforeEach(() => {
    TestBed.configureTestingModule({ providers: [provideRouter([])] });
  });

  function render() {
    const fixture = TestBed.createComponent(KitFiguresSection);
    fixture.detectChanges();
    return fixture.nativeElement as HTMLElement;
  }

  it('has a card for each figure', () => {
    const element = render();

    expect([...element.querySelectorAll(':scope > erp-card')].map((card) => card.querySelector('.title')?.textContent?.trim())).toEqual(['Stat tile', 'Bar list', 'Meter', 'Donut chart', 'Trend chart']);
  });

  it('shows the tile raised and plain, read and pressed, with a figure, without one and with one on its way', () => {
    const element = render();
    const tiles = [...element.querySelectorAll('erp-stat-tile')];

    expect(new Set(tiles.map((tile) => tile.getAttribute('data-variant')))).toEqual(new Set(['raised', 'plain']));
    expect(tiles.some((tile) => tile.querySelector('a.tile'))).toBe(true);
    expect(tiles.some((tile) => tile.querySelector('div.tile'))).toBe(true);
    expect(tiles.some((tile) => tile.querySelector('erp-skeleton'))).toBe(true);
    expect(tiles.some((tile) => tile.querySelector('.value')?.textContent === '–')).toBe(true);
    expect(tiles.filter((tile) => tile.querySelector('erp-status-badge')).length).toBe(5);
  });

  it('shows the bar list with links and without, and the meter from nothing to all', () => {
    const element = render();

    expect(element.querySelectorAll('erp-bar-list').length).toBe(3);
    expect(element.querySelectorAll('erp-bar-list a.row').length).toBe(5);
    expect([...element.querySelectorAll('erp-meter[data-shape="bar"] [role="meter"]')].map((meter) => `${meter.getAttribute('aria-valuenow')}/${meter.getAttribute('aria-valuemax')}`)).toEqual([
      '1184/1331',
      '2/8063',
      '12/12',
      '0/12',
      '0/0',
    ]);
  });

  it('shows the tiles with a hue each and one with its well filled, and the meter bent into rings of three hues', () => {
    const element = render();

    expect(new Set([...element.querySelectorAll('erp-stat-tile .glyph')].map((glyph) => glyph.getAttribute('data-tone')))).toEqual(new Set(['primary', 'accent', 'secondary']));
    expect(element.querySelectorAll('erp-stat-tile .glyph[data-filled]').length).toBe(1);
    expect([...element.querySelectorAll('erp-meter[data-shape="ring"]')].map((meter) => meter.getAttribute('data-tone'))).toEqual(['primary', 'accent', 'secondary']);
  });

  it('shows the donut with every tone a part can have and never the third hue beside the first, and the trend with three series and with one', () => {
    const element = render();
    const rings = [...element.querySelectorAll('erp-donut-chart')];

    expect(rings.length).toBe(2);
    expect([...rings[0].querySelectorAll('.arc')].map((arc) => arc.getAttribute('data-tone'))).toEqual(['primary', 'accent', 'secondary', 'neutral', 'muted']);
    expect(rings[1].hasAttribute('data-stacked')).toBe(true);
    expect([...element.querySelectorAll('erp-trend-chart')].map((chart) => chart.querySelectorAll('.area').length)).toEqual([3, 1]);
  });

  it('has no accessibility violations', async () => {
    await expectNoAxeViolations(render());
  });
});
