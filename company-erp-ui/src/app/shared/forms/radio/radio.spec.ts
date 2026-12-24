import { Component, signal, viewChildren } from '@angular/core';
import { TestBed } from '@angular/core/testing';
import { expectNoAxeViolations } from '../../../../testing/axe';
import { Radio } from './radio';

const SUPPLIERS = ['A', 'B', 'C'] as const;

/** Two questions, each a row, with an answer in every column: what the radio is for. */
@Component({
  imports: [Radio],
  template: `
    <table>
      <tbody>
        @for (item of ['gasket', 'valve']; track item) {
          <tr>
            <th scope="row">{{ item }}</th>
            @for (supplier of suppliers; track supplier) {
              <td>
                <erp-radio
                  [name]="'item-' + item"
                  [checked]="chosen()[item] === supplier"
                  [disabled]="supplier === off()"
                  [context]="'from ' + supplier + ' for the ' + item"
                  (chosen)="choose(item, supplier)"
                  >13.00 <strong>Lowest</strong></erp-radio
                >
              </td>
            }
          </tr>
        }
      </tbody>
    </table>
  `,
})
class Host {
  readonly suppliers = SUPPLIERS;
  readonly chosen = signal<Readonly<Record<string, string>>>({ gasket: 'A' });
  readonly off = signal<string | null>(null);
  readonly said: string[] = [];
  readonly radios = viewChildren(Radio);

  choose(item: string, supplier: string): void {
    this.said.push(`${item} ${supplier}`);
    this.chosen.update((now) => ({ ...now, [item]: supplier }));
  }
}

describe('Radio', () => {
  function render() {
    const fixture = TestBed.createComponent(Host);
    fixture.detectChanges();
    const element = fixture.nativeElement as HTMLElement;
    const natives = () => [...element.querySelectorAll<HTMLInputElement>('input[type="radio"]')];
    const checked = () => natives().map((radio) => radio.checked);
    return { fixture, host: fixture.componentInstance, element, natives, checked };
  }

  it('is a native radio in the group of its name, so that one of each group is chosen', () => {
    const { natives, checked } = render();

    expect(natives().map((radio) => radio.name)).toEqual(['item-gasket', 'item-gasket', 'item-gasket', 'item-valve', 'item-valve', 'item-valve']);
    expect(checked()).toEqual([true, false, false, false, false, false]);
  });

  it('is named by what is written in it, and by its place in words for a person who cannot see the row and the column', () => {
    const { element } = render();
    const label = element.querySelectorAll('label')[1];

    expect(label.querySelector('input')).not.toBeNull();
    expect(label.textContent?.replace(/\s+/g, ' ').trim()).toBe('13.00 Lowest from B for the gasket');
    expect(label.querySelector('.hidden')?.textContent?.trim()).toBe('from B for the gasket');
  });

  it('says that a person chose it, by the radio or by its words, and shows what it is told', () => {
    const { fixture, host, natives, checked, element } = render();

    natives()[2].click();
    fixture.detectChanges();
    expect(checked()).toEqual([false, false, true, false, false, false]);

    (element.querySelectorAll('strong')[4] as HTMLElement).click();
    fixture.detectChanges();
    expect(host.said).toEqual(['gasket C', 'valve B']);
    expect(checked()).toEqual([false, false, true, false, true, false]);

    host.chosen.set({ gasket: 'B' });
    fixture.detectChanges();
    expect(checked()).toEqual([false, true, false, false, false, false]);
  });

  it('cannot be chosen while it is disabled', () => {
    const { fixture, host, natives, element } = render();
    host.off.set('B');
    fixture.detectChanges();

    expect(natives().map((radio) => radio.disabled)).toEqual([false, true, false, false, true, false]);
    expect(element.querySelectorAll('label[data-disabled]')).toHaveLength(2);
    natives()[1].click();
    expect(host.said).toEqual([]);
  });

  it('takes the keyboard when it is asked to', () => {
    const { fixture, host, natives } = render();
    document.body.append(fixture.nativeElement);

    host.radios()[4].focus();

    expect(document.activeElement).toBe(natives()[4]);
    (fixture.nativeElement as HTMLElement).remove();
  });

  it('has no violations', async () => {
    const { fixture, host, element } = render();
    await expectNoAxeViolations(element);

    host.off.set('C');
    fixture.detectChanges();
    await expectNoAxeViolations(element);
  });
});
