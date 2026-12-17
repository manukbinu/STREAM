import { Component, signal } from '@angular/core';
import { TestBed } from '@angular/core/testing';
import { provideRouter } from '@angular/router';
import { expectNoAxeViolations } from '../../../../testing/axe';
import { textOf } from '../../../../testing/dom';
import { BarList, type BarListItem } from './bar-list';

const GROUPS: readonly BarListItem[] = [
  { label: 'Mechanical', detail: '14', value: 372, description: '28% of the items', route: '/procurement/items', queryParams: { productGroupId: 7 } },
  { label: 'Electrical', detail: '32', value: 186 },
  { label: 'Chemicals', value: 0 },
];

@Component({
  imports: [BarList],
  template: '<erp-bar-list [label]="label()" [items]="items()" [unit]="unit()" [max]="max()" [caption]="caption()" />',
})
class Host {
  readonly label = signal('Items by main group');
  readonly items = signal<readonly BarListItem[]>(GROUPS);
  readonly unit = signal<string | undefined>('items');
  readonly max = signal<number | undefined>(undefined);
  readonly caption = signal<string | undefined>(undefined);
}

describe('BarList', () => {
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
      rows: () => [...element.querySelectorAll<HTMLElement>('.row')],
      widths: () => [...element.querySelectorAll<HTMLElement>('.row')].map((row) => row.querySelector<HTMLElement>('.bar')?.style.inlineSize ?? null),
    };
  }

  it('is a list a screen reader can count, named by what it shows', () => {
    const { element } = render();
    const list = element.querySelector('ol') as HTMLElement;

    expect(list.getAttribute('aria-label')).toBe('Items by main group');
    expect(list.querySelectorAll('li').length).toBe(3);
  });

  it('says every figure in words, in the order it is given, with what it counts for a screen reader', () => {
    const { rows } = render();

    expect(rows().map(textOf)).toEqual(['14 Mechanical 372 items', '32 Electrical 186 items', 'Chemicals 0 items']);
  });

  it('writes large figures for the person to read', () => {
    const { fixture, host, element } = render();

    host.items.set([{ label: 'China', value: 12897 }]);
    fixture.detectChanges();

    expect(element.querySelector('.value')?.textContent).toContain('12,897');
  });

  it('draws each bar as long as its figure is large against the largest, and none for nothing', () => {
    const { widths } = render();

    expect(widths()).toEqual(['100%', '50%', null]);
  });

  it('measures against the figure it is told a full bar stands for, and never draws past the end', () => {
    const { fixture, host, widths } = render();

    host.max.set(744);
    fixture.detectChanges();
    expect(widths()).toEqual(['50%', '25%', null]);

    host.max.set(100);
    fixture.detectChanges();
    expect(widths()).toEqual(['100%', '50%', null]);
  });

  it('hides the bars from a screen reader: the words are the figures', () => {
    const { element } = render();

    expect([...element.querySelectorAll('.track')].every((track) => track.getAttribute('aria-hidden') === 'true')).toBe(true);
  });

  it('makes a row with somewhere to go a link to it, and leaves the others to be read', () => {
    const { rows } = render();

    expect(rows().map((row) => row.tagName)).toEqual(['A', 'DIV', 'DIV']);
    expect(rows()[0].getAttribute('href')).toBe('/procurement/items?productGroupId=7');
  });

  it('gives a row its sentence as a description, beside its figure', () => {
    const { rows } = render();
    const described = rows()[0].getAttribute('aria-describedby');

    expect(described).not.toBeNull();
    expect(textOf(document.getElementById(described!.split(' ')[0])!)).toBe('28% of the items');
    expect(rows()[1].getAttribute('aria-describedby')).toBeNull();
  });

  it('says what it leaves out, in words, when it is told', () => {
    const { fixture, host, element } = render();
    expect(element.querySelector('.caption')).toBeNull();

    host.caption.set('and 16 more groups with 131 items');
    fixture.detectChanges();

    expect(textOf(element.querySelector('.caption')!)).toBe('and 16 more groups with 131 items');
  });

  it('is an empty list when there is nothing to count', () => {
    const { fixture, host, element } = render();

    host.items.set([]);
    fixture.detectChanges();

    expect(element.querySelectorAll('li').length).toBe(0);
  });

  it('has no accessibility violations', async () => {
    const { fixture, host, element } = render();
    host.caption.set('and 16 more groups with 131 items');
    fixture.detectChanges();

    await expectNoAxeViolations(element);
  });
});
