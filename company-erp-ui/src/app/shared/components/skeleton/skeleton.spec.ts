import { Component, signal } from '@angular/core';
import { TestBed } from '@angular/core/testing';
import { expectNoAxeViolations } from '../../../../testing/axe';
import { Skeleton, type SkeletonShape } from './skeleton';

@Component({
  imports: [Skeleton],
  template: `<div aria-busy="true"><erp-skeleton [shape]="shape()" [width]="width()" [height]="height()" /></div>`,
})
class Host {
  readonly shape = signal<SkeletonShape>('line');
  readonly width = signal<string | undefined>(undefined);
  readonly height = signal<string | undefined>(undefined);
}

describe('Skeleton', () => {
  function render() {
    const fixture = TestBed.createComponent(Host);
    fixture.detectChanges();
    const skeleton = () => (fixture.nativeElement as HTMLElement).querySelector('erp-skeleton') as HTMLElement;
    return { fixture, host: fixture.componentInstance, skeleton, update: () => fixture.detectChanges() };
  }

  it('is a line by default, and decoration: hidden from assistive technology', () => {
    const { skeleton } = render();

    expect(skeleton().dataset['shape']).toBe('line');
    expect(skeleton().getAttribute('aria-hidden')).toBe('true');
  });

  it.each(['line', 'block', 'circle'] as const)('can be a %s', (shape) => {
    const { host, skeleton, update } = render();

    host.shape.set(shape);
    update();

    expect(skeleton().dataset['shape']).toBe(shape);
  });

  it('takes the width and height it is given, and none of its own until then', () => {
    const { host, skeleton, update } = render();
    expect(skeleton().style.width).toBe('');
    expect(skeleton().style.height).toBe('');

    host.width.set('60%');
    host.height.set('2rem');
    update();

    expect(skeleton().style.width).toBe('60%');
    expect(skeleton().style.height).toBe('2rem');
  });

  it('has no accessibility violations', async () => {
    const { fixture } = render();

    await expectNoAxeViolations(fixture.nativeElement);
  });
});
