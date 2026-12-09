import { Component, signal } from '@angular/core';
import { TestBed } from '@angular/core/testing';
import { expectNoAxeViolations } from '../../../../testing/axe';
import { Icon, type IconSize } from './icon';
import { ICON_NAMES, type IconName } from './icons';

@Component({
  imports: [Icon],
  template: '<erp-icon [name]="name()" [size]="size()" [label]="label()" />',
})
class Host {
  readonly name = signal<IconName>('save');
  readonly size = signal<IconSize>('md');
  readonly label = signal('');
}

describe('Icon', () => {
  function render() {
    const fixture = TestBed.createComponent(Host);
    fixture.detectChanges();
    const element = fixture.nativeElement as HTMLElement;
    return { fixture, host: fixture.componentInstance, icon: element.querySelector('erp-icon') as HTMLElement, element };
  }

  it('draws an svg', () => {
    const { icon } = render();

    expect(icon.querySelector('svg')).not.toBeNull();
    expect(icon.querySelectorAll('svg path').length).toBeGreaterThan(0);
  });

  it('is decoration by default: hidden from assistive technology', () => {
    const { icon } = render();

    expect(icon.getAttribute('aria-hidden')).toBe('true');
    expect(icon.hasAttribute('role')).toBe(false);
    expect(icon.hasAttribute('aria-label')).toBe(false);
  });

  it('has a name and a role when it stands alone', async () => {
    const { fixture, host, icon } = render();

    host.label.set('Saved');
    fixture.detectChanges();

    expect(icon.getAttribute('role')).toBe('img');
    expect(icon.getAttribute('aria-label')).toBe('Saved');
    expect(icon.hasAttribute('aria-hidden')).toBe(false);
    await expectNoAxeViolations(fixture.nativeElement);
  });

  it('is medium unless told otherwise', () => {
    const { fixture, host, icon } = render();
    expect(icon.getAttribute('data-size')).toBe('md');

    host.size.set('xl');
    fixture.detectChanges();
    expect(icon.getAttribute('data-size')).toBe('xl');
  });

  it('follows its name', () => {
    const { fixture, host, icon } = render();
    const first = icon.querySelector('svg')?.innerHTML;

    host.name.set('trash-2');
    fixture.detectChanges();

    expect(icon.querySelector('svg')?.innerHTML).not.toBe(first);
  });

  it.each(ICON_NAMES)('has a working drawing for "%s"', (name) => {
    const { fixture, host, icon } = render();

    host.name.set(name);
    fixture.detectChanges();

    expect(icon.querySelectorAll('svg > *').length).toBeGreaterThan(0);
  });

  it('is accessible', async () => {
    const { element } = render();

    await expectNoAxeViolations(element);
  });
});
