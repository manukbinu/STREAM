import { Component, signal } from '@angular/core';
import { TestBed } from '@angular/core/testing';
import { expectNoAxeViolations } from '../../../../testing/axe';
import { DEFAULT_UI_TEXT, UI_TEXT } from '../../ui-text';
import { Spinner, type SpinnerSize, type SpinnerTone } from './spinner';

@Component({
  imports: [Spinner],
  template: '<erp-spinner [size]="size()" [tone]="tone()" [label]="label()" />',
})
class Host {
  readonly size = signal<SpinnerSize>('md');
  readonly tone = signal<SpinnerTone>('primary');
  readonly label = signal<string | undefined>(undefined);
}

describe('Spinner', () => {
  function render() {
    const fixture = TestBed.createComponent(Host);
    fixture.detectChanges();
    return { fixture, host: fixture.componentInstance, spinner: (fixture.nativeElement as HTMLElement).querySelector('erp-spinner') as HTMLElement };
  }

  it('announces itself as a progress indicator named "Loading"', () => {
    const { spinner } = render();

    expect(spinner.getAttribute('role')).toBe('progressbar');
    expect(spinner.getAttribute('aria-label')).toBe(DEFAULT_UI_TEXT.loading);
    expect(spinner.hasAttribute('aria-hidden')).toBe(false);
  });

  it('can say something more specific', () => {
    const { fixture, host, spinner } = render();

    host.label.set('Loading companies');
    fixture.detectChanges();

    expect(spinner.getAttribute('aria-label')).toBe('Loading companies');
  });

  it('is decoration when its label is empty, so a screen reader does not say "loading" twice', () => {
    const { fixture, host, spinner } = render();

    host.label.set('');
    fixture.detectChanges();

    expect(spinner.hasAttribute('role')).toBe(false);
    expect(spinner.hasAttribute('aria-label')).toBe(false);
    expect(spinner.getAttribute('aria-hidden')).toBe('true');
  });

  it('uses the application\'s wording, so another language is one provider away', () => {
    TestBed.configureTestingModule({ providers: [{ provide: UI_TEXT, useValue: { ...DEFAULT_UI_TEXT, loading: 'Wird geladen' } }] });
    const { spinner } = render();

    expect(spinner.getAttribute('aria-label')).toBe('Wird geladen');
  });

  it('reflects its size and tone', () => {
    const { fixture, host, spinner } = render();
    expect([spinner.getAttribute('data-size'), spinner.getAttribute('data-tone')]).toEqual(['md', 'primary']);

    host.size.set('xl');
    host.tone.set('inherit');
    fixture.detectChanges();

    expect([spinner.getAttribute('data-size'), spinner.getAttribute('data-tone')]).toEqual(['xl', 'inherit']);
  });

  it('is accessible, labelled or decorative', async () => {
    const { fixture, host } = render();
    await expectNoAxeViolations(fixture.nativeElement);

    host.label.set('');
    fixture.detectChanges();
    await expectNoAxeViolations(fixture.nativeElement);
  });
});
