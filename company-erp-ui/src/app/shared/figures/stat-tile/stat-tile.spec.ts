import { Component, signal } from '@angular/core';
import { TestBed } from '@angular/core/testing';
import { Router, provideRouter } from '@angular/router';
import { expectNoAxeViolations } from '../../../../testing/axe';
import { textOf } from '../../../../testing/dom';
import type { IconName } from '../../components/icon/icons';
import type { BadgeTone } from '../../display/status-badge/status-badge';
import { StatTile, type StatTileVariant } from './stat-tile';

@Component({
  imports: [StatTile],
  template: `
    <erp-stat-tile
      [label]="label()"
      [value]="value()"
      [hint]="hint()"
      [icon]="icon()"
      [tone]="tone()"
      [route]="route()"
      [queryParams]="queryParams()"
      [loading]="loading()"
      [variant]="variant()"
    />
  `,
})
class Host {
  readonly label = signal('Customers');
  readonly value = signal<number | string | null>(84);
  readonly hint = signal<string | undefined>('81 active');
  readonly icon = signal<IconName | undefined>('handshake');
  readonly tone = signal<BadgeTone | undefined>(undefined);
  readonly route = signal<string | undefined>(undefined);
  readonly queryParams = signal<Record<string, string> | undefined>(undefined);
  readonly loading = signal(false);
  readonly variant = signal<StatTileVariant>('raised');
}

describe('StatTile', () => {
  beforeEach(() => {
    TestBed.configureTestingModule({ providers: [provideRouter([])] });
  });

  function render() {
    const fixture = TestBed.createComponent(Host);
    fixture.detectChanges();
    const element = fixture.nativeElement as HTMLElement;
    return { fixture, host: fixture.componentInstance, element, tile: () => element.querySelector('.tile') as HTMLElement };
  }

  it('says what it counts, the figure and the line about it, in that order', () => {
    const { tile } = render();

    expect(textOf(tile())).toBe('Customers 84 81 active');
  });

  it('writes a number for the person to read, and shows text as it is given', () => {
    const { fixture, host, element } = render();

    host.value.set(8063);
    fixture.detectChanges();
    expect(element.querySelector('.value')?.textContent).toBe('8,063');

    host.value.set('12.9K');
    fixture.detectChanges();
    expect(element.querySelector('.value')?.textContent).toBe('12.9K');
  });

  it('shows a dash for a figure there is none of yet, and zero as zero', () => {
    const { fixture, host, element } = render();

    host.value.set(null);
    fixture.detectChanges();
    expect(element.querySelector('.value')?.textContent).toBe('–');

    host.value.set(0);
    fixture.detectChanges();
    expect(element.querySelector('.value')?.textContent).toBe('0');
  });

  it('stands a placeholder in for a figure that is on its way, and keeps a figure it already has while it is read again', () => {
    const { fixture, host, element } = render();

    host.loading.set(true);
    fixture.detectChanges();
    expect(element.querySelector('erp-skeleton')).toBeNull();
    expect(element.querySelector('.value')?.textContent).toBe('84');

    host.value.set(null);
    fixture.detectChanges();
    expect(element.querySelector('erp-skeleton')).not.toBeNull();
    expect(element.querySelector('.value')).toBeNull();
  });

  it('is only read when it has nowhere to go: nothing to press, nothing to tab to', () => {
    const { tile } = render();

    expect(tile().tagName).toBe('DIV');
    expect(tile().querySelector('a, button, [tabindex]')).toBeNull();
  });

  it('is one link to the list it counts when it is given a route, narrowed by the query', () => {
    const { fixture, host, tile } = render();

    host.route.set('/operations/rfqs');
    host.queryParams.set({ status: 'submitted' });
    fixture.detectChanges();

    expect(tile().tagName).toBe('A');
    expect(tile().getAttribute('href')).toBe('/operations/rfqs?status=submitted');
    expect(textOf(tile())).toBe('Customers 84 81 active');
  });

  it('goes there when it is pressed', async () => {
    @Component({ template: '' })
    class Blank {}
    TestBed.resetTestingModule();
    TestBed.configureTestingModule({ providers: [provideRouter([{ path: 'operations/customers', component: Blank }])] });
    const { fixture, host, tile } = render();
    host.route.set('/operations/customers');
    fixture.detectChanges();

    tile().click();
    await fixture.whenStable();

    expect(TestBed.inject(Router).url).toBe('/operations/customers');
  });

  it('draws its name as a status badge when it stands for a status: a dot and the word, never the colour alone', () => {
    const { fixture, host, element } = render();

    host.label.set('Waiting for approval');
    host.tone.set('info');
    fixture.detectChanges();

    const badge = element.querySelector('erp-status-badge') as HTMLElement;
    expect(badge.getAttribute('data-tone')).toBe('info');
    expect(textOf(badge)).toBe('Waiting for approval');
    expect(element.querySelector('.text > .label')).toBeNull();
  });

  it('puts its drawing in a well of the brand, or of the hue it is given to tell a row of tiles apart', () => {
    @Component({ imports: [StatTile], template: '<erp-stat-tile label="Items" icon="package" iconTone="accent" [value]="1" /><erp-stat-tile label="RFQs" icon="package" [value]="1" />' })
    class Row {}
    const fixture = TestBed.createComponent(Row);
    fixture.detectChanges();

    expect([...(fixture.nativeElement as HTMLElement).querySelectorAll('.glyph')].map((glyph) => glyph.getAttribute('data-tone'))).toEqual(['accent', 'primary']);
  });

  it('can fill the well of the one tile that leads, instead of tinting it', () => {
    @Component({ imports: [StatTile], template: '<erp-stat-tile label="RFQs" icon="package" iconFilled [value]="1" /><erp-stat-tile label="Items" icon="package" [value]="1" />' })
    class Row {}
    const fixture = TestBed.createComponent(Row);
    fixture.detectChanges();

    expect([...(fixture.nativeElement as HTMLElement).querySelectorAll('.glyph')].map((glyph) => glyph.hasAttribute('data-filled'))).toEqual([true, false]);
  });

  it.each<StatTileVariant>(['raised', 'plain'])('can be %s', (variant) => {
    const { fixture, host, element } = render();

    host.variant.set(variant);
    fixture.detectChanges();

    expect(element.querySelector('erp-stat-tile')?.getAttribute('data-variant')).toBe(variant);
  });

  it('keeps its drawings out of what a screen reader says', () => {
    const { fixture, host, element } = render();
    host.route.set('/operations/customers');
    fixture.detectChanges();

    const icons = [...element.querySelectorAll('erp-icon')];
    expect(icons.length).toBe(2);
    expect(icons.every((icon) => icon.getAttribute('aria-hidden') === 'true')).toBe(true);
  });

  it.each([
    ['read', undefined, undefined],
    ['a link', '/operations/customers', undefined],
    ['a status that is a link', '/operations/rfqs', 'warning' as const],
  ])('has no accessibility violations when it is %s', async (_name, route, tone) => {
    const { fixture, host, element } = render();
    host.route.set(route);
    host.tone.set(tone);
    fixture.detectChanges();

    await expectNoAxeViolations(element);
  });
});
