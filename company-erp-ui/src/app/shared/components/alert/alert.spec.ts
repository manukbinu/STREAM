import { Component, signal } from '@angular/core';
import { TestBed } from '@angular/core/testing';
import { expectNoAxeViolations } from '../../../../testing/axe';
import { DEFAULT_UI_TEXT } from '../../ui-text';
import { Alert, type AlertTone } from './alert';

@Component({
  imports: [Alert],
  template: `
    <erp-alert [tone]="tone()" [heading]="heading()" [dismissible]="dismissible()" (dismissed)="dismissals.update((n) => n + 1)">
      The company could not be saved.
    </erp-alert>
  `,
})
class Host {
  readonly tone = signal<AlertTone>('info');
  readonly heading = signal<string | undefined>(undefined);
  readonly dismissible = signal(false);
  readonly dismissals = signal(0);
}

const TONES: AlertTone[] = ['info', 'success', 'warning', 'danger'];

describe('Alert', () => {
  function render() {
    const fixture = TestBed.createComponent(Host);
    fixture.detectChanges();
    const element = fixture.nativeElement as HTMLElement;
    return { fixture, host: fixture.componentInstance, element, alert: () => element.querySelector('.alert') as HTMLElement };
  }

  it('shows its message', () => {
    const { alert } = render();

    expect(alert().textContent).toContain('The company could not be saved.');
  });

  it.each([
    ['info', 'status'],
    ['success', 'status'],
    ['warning', 'alert'],
    ['danger', 'alert'],
  ] as const)('a %s alert is announced as "%s"', (tone, role) => {
    const { fixture, host, alert } = render();

    host.tone.set(tone);
    fixture.detectChanges();

    expect(alert().getAttribute('role')).toBe(role);
    expect(alert().getAttribute('data-tone')).toBe(tone);
  });

  it('never relies on colour alone: every tone has its own icon', () => {
    const { fixture, host, element } = render();
    const drawings = new Set<string>();

    for (const tone of TONES) {
      host.tone.set(tone);
      fixture.detectChanges();
      drawings.add(element.querySelector('.icon svg')?.innerHTML ?? '');
    }

    expect(drawings.size).toBe(TONES.length);
    expect(drawings.has('')).toBe(false);
  });

  it('can have a heading', () => {
    const { fixture, host, alert } = render();
    expect(alert().querySelector('.heading')).toBeNull();

    host.heading.set('Save failed');
    fixture.detectChanges();

    expect(alert().querySelector('.heading')?.textContent).toBe('Save failed');
  });

  it('has no close button unless it can be dismissed', () => {
    const { alert } = render();

    expect(alert().querySelector('button')).toBeNull();
  });

  it('can be dismissed, and says so through (dismissed) rather than removing itself', () => {
    const { fixture, host, alert } = render();
    host.dismissible.set(true);
    fixture.detectChanges();
    const close = alert().querySelector('button') as HTMLButtonElement;

    close.click();

    expect(close.getAttribute('aria-label')).toBe(DEFAULT_UI_TEXT.dismiss);
    expect(host.dismissals()).toBe(1);
    expect(alert()).not.toBeNull();
  });

  it.each(TONES)('a %s alert, with a heading and a close button, is accessible', async (tone) => {
    const { fixture, host, element } = render();
    host.tone.set(tone);
    host.heading.set('Heads up');
    host.dismissible.set(true);
    fixture.detectChanges();

    await expectNoAxeViolations(element);
  });
});
