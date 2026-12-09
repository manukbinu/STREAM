import { Component, signal } from '@angular/core';
import { TestBed } from '@angular/core/testing';
import { expectNoAxeViolations } from '../../../../testing/axe';
import type { IconName } from '../../components/icon/icons';
import { StatusBadge, type StatusTone } from './status-badge';

const TONES: readonly StatusTone[] = ['neutral', 'success', 'warning', 'danger', 'info'];

@Component({
  imports: [StatusBadge],
  template: `
    <erp-status-badge [tone]="tone()" [label]="label()" [icon]="icon()">{{ content() }}</erp-status-badge>
  `,
})
class Host {
  readonly tone = signal<StatusTone>('neutral');
  readonly icon = signal<IconName | undefined>(undefined);
  readonly label = signal<string | undefined>('Active');
  readonly content = signal('');
}

describe('StatusBadge', () => {
  function render() {
    const fixture = TestBed.createComponent(Host);
    fixture.detectChanges();
    const element = fixture.nativeElement as HTMLElement;
    const badge = element.querySelector('erp-status-badge') as HTMLElement;
    return { fixture, host: fixture.componentInstance, element, badge };
  }

  it('is neutral unless told otherwise', () => {
    @Component({ imports: [StatusBadge], template: '<erp-status-badge label="Draft" />' })
    class Plain {}

    const fixture = TestBed.createComponent(Plain);
    fixture.detectChanges();

    expect((fixture.nativeElement as HTMLElement).querySelector('erp-status-badge')?.getAttribute('data-tone')).toBe('neutral');
  });

  it.each(TONES)('can be %s', (tone) => {
    const { fixture, host, badge } = render();

    host.tone.set(tone);
    fixture.detectChanges();

    expect(badge.getAttribute('data-tone')).toBe(tone);
  });

  it('says its label', () => {
    const { badge } = render();

    expect(badge.textContent?.trim()).toBe('Active');
  });

  it('says what is written inside the tag when there is no label', () => {
    const { fixture, host, badge } = render();
    host.label.set(undefined);
    host.content.set('Overdue');
    fixture.detectChanges();

    expect(badge.textContent?.trim()).toBe('Overdue');
  });

  it('follows its label', () => {
    const { fixture, host, badge } = render();

    host.label.set('Closed');
    fixture.detectChanges();

    expect(badge.textContent?.trim()).toBe('Closed');
  });

  it('is never colour alone: the words are text, and the dot only repeats them, hidden from assistive technology', () => {
    const { badge } = render();
    const dot = badge.querySelector('.dot') as HTMLElement;

    expect(dot).not.toBeNull();
    expect(dot.getAttribute('aria-hidden')).toBe('true');
    expect(dot.textContent).toBe('');
    expect(badge.querySelector('.label')?.textContent?.trim()).toBe('Active');
  });

  it('can have a drawing in place of the dot, and still says its words', () => {
    const { fixture, host, badge } = render();
    host.icon.set('lock');
    host.label.set('Locked');
    host.tone.set('danger');
    fixture.detectChanges();

    expect(badge.querySelector('.dot')).toBeNull();
    const icon = badge.querySelector('erp-icon') as HTMLElement;
    expect(icon.querySelector('svg')).not.toBeNull();
    expect(icon.getAttribute('aria-hidden')).toBe('true');
    expect(badge.textContent?.trim()).toBe('Locked');
  });

  it('goes back to the dot when the drawing is taken away', () => {
    const { fixture, host, badge } = render();
    host.icon.set('lock');
    fixture.detectChanges();
    host.icon.set(undefined);
    fixture.detectChanges();

    expect(badge.querySelector('erp-icon')).toBeNull();
    expect(badge.querySelector('.dot')).not.toBeNull();
  });

  it('is plain content, not something that can be pressed or tabbed to', () => {
    const { badge } = render();

    expect(badge.querySelector('button, a, [tabindex]')).toBeNull();
    expect(badge.hasAttribute('role')).toBe(false);
  });

  it.each(TONES)('has no accessibility violations as %s', async (tone) => {
    const { fixture, host, element } = render();
    host.tone.set(tone);
    fixture.detectChanges();

    await expectNoAxeViolations(element);
  });

  it.each(TONES)('has no accessibility violations as %s with a drawing', async (tone) => {
    const { fixture, host, element } = render();
    host.tone.set(tone);
    host.icon.set('circle-check');
    fixture.detectChanges();

    await expectNoAxeViolations(element);
  });
});
