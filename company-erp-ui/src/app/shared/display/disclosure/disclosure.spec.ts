import { Component, signal } from '@angular/core';
import { TestBed } from '@angular/core/testing';
import { expectNoAxeViolations } from '../../../../testing/axe';
import { Disclosure } from './disclosure';

@Component({
  imports: [Disclosure],
  template: `
    <erp-disclosure label="Technical details" [plain]="plain()" [(open)]="open"><p class="inside">The request id is 42.</p></erp-disclosure>
  `,
})
class Host {
  readonly open = signal(false);
  readonly plain = signal(false);
}

describe('Disclosure', () => {
  function render() {
    const fixture = TestBed.createComponent(Host);
    fixture.detectChanges();
    const element = fixture.nativeElement as HTMLElement;
    const details = () => element.querySelector('details') as HTMLDetailsElement;
    /** What the browser does when the summary is pressed (or Enter or Space is pressed on it): the state flips and `toggle` is said. */
    const press = async () => {
      details().open = !details().open;
      details().dispatchEvent(new Event('toggle'));
      fixture.detectChanges();
      await fixture.whenStable();
    };
    return { fixture, host: fixture.componentInstance, element, details, press };
  }

  it('is a disclosure of the browser, shut to start, whose summary has the words of the label', () => {
    const { element, details } = render();

    expect(details().open).toBe(false);
    expect(element.querySelector('summary')?.textContent?.trim()).toBe('Technical details');
    expect(element.querySelector('.inside')?.textContent).toBe('The request id is 42.');
  });

  it('holds whether it is open, and follows the person who opens and shuts it', async () => {
    const { host, press } = render();

    await press();
    expect(host.open()).toBe(true);

    await press();
    expect(host.open()).toBe(false);
  });

  it('is opened by the screen when the screen says so, and shut again', () => {
    const { fixture, host, details } = render();

    host.open.set(true);
    fixture.detectChanges();
    expect(details().open).toBe(true);

    host.open.set(false);
    fixture.detectChanges();
    expect(details().open).toBe(false);
  });

  it('can be one among other lines, which is for the stylesheet: it opens and shuts as any other', async () => {
    const { fixture, host, element, press } = render();
    const plain = () => element.querySelector('erp-disclosure')?.hasAttribute('data-plain');
    expect(plain()).toBe(false);

    host.plain.set(true);
    fixture.detectChanges();
    expect(plain()).toBe(true);

    await press();
    expect(host.open()).toBe(true);
    await expectNoAxeViolations(element);
  });

  it('has the mark that turns, which is decoration, and no violations shut or open', async () => {
    const { element, press } = render();
    expect(element.querySelector('.chevron')?.getAttribute('aria-hidden')).toBe('true');

    await expectNoAxeViolations(element);
    await press();
    await expectNoAxeViolations(element);
  });
});
