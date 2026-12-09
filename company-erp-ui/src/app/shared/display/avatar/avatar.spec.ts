import { Component, signal } from '@angular/core';
import { TestBed } from '@angular/core/testing';
import { expectNoAxeViolations } from '../../../../testing/axe';
import { Avatar, type AvatarSize, type AvatarTone } from './avatar';

@Component({
  imports: [Avatar],
  template: '<erp-avatar [name]="name()" [src]="src()" [size]="size()" [tone]="tone()" [label]="label()" />',
})
class Host {
  readonly name = signal<string | null | undefined>('Ada Lovelace');
  readonly src = signal<string | null | undefined>(undefined);
  readonly size = signal<AvatarSize>('md');
  readonly tone = signal<AvatarTone>('brand');
  readonly label = signal<string | undefined>(undefined);
}

describe('Avatar', () => {
  function render() {
    const fixture = TestBed.createComponent(Host);
    fixture.detectChanges();
    const element = fixture.nativeElement as HTMLElement;
    const avatar = element.querySelector('erp-avatar') as HTMLElement;
    return {
      fixture,
      host: fixture.componentInstance,
      element,
      avatar,
      initials: () => avatar.querySelector('.initials') as HTMLElement,
      photo: () => avatar.querySelector<HTMLImageElement>('img.photo'),
    };
  }

  it('shows the initials of the name', () => {
    const { fixture, host, initials } = render();
    expect(initials().getAttribute('data-initials')).toBe('AL');

    host.name.set('grace hopper');
    fixture.detectChanges();
    expect(initials().getAttribute('data-initials')).toBe('GH');
  });

  it('shows "?" when there is no name yet, and does not fail', () => {
    const { fixture, host, initials } = render();

    for (const name of ['', '   ', null, undefined]) {
      host.name.set(name);
      fixture.detectChanges();
      expect(initials().getAttribute('data-initials')).toBe('?');
    }
  });

  describe('the size', () => {
    it('is medium unless told otherwise', () => {
      expect(render().avatar.getAttribute('data-size')).toBe('md');
    });

    it.each(['sm', 'md', 'lg'] as const)('can be %s', (size) => {
      const { fixture, host, avatar } = render();

      host.size.set(size);
      fixture.detectChanges();

      expect(avatar.getAttribute('data-size')).toBe(size);
    });
  });

  describe('the tone', () => {
    it('is the brand tint unless told otherwise', () => {
      expect(render().avatar.getAttribute('data-tone')).toBe('brand');
    });

    it('can be a plain raised disc', () => {
      const { fixture, host, avatar } = render();

      host.tone.set('neutral');
      fixture.detectChanges();

      expect(avatar.getAttribute('data-tone')).toBe('neutral');
    });
  });

  describe('for assistive technology', () => {
    it('is decoration unless it has a label, because the name it stands for is written next to it', () => {
      const { avatar } = render();

      expect(avatar.getAttribute('aria-hidden')).toBe('true');
      expect(avatar.hasAttribute('role')).toBe(false);
      expect(avatar.hasAttribute('aria-label')).toBe(false);
    });

    it('is an image with that name when it has a label', () => {
      const { fixture, host, avatar } = render();

      host.label.set('Signed in as Ada Lovelace');
      fixture.detectChanges();

      expect(avatar.getAttribute('role')).toBe('img');
      expect(avatar.getAttribute('aria-label')).toBe('Signed in as Ada Lovelace');
      expect(avatar.hasAttribute('aria-hidden')).toBe(false);
    });

    it('is decoration again when the label is taken away', () => {
      const { fixture, host, avatar } = render();
      host.label.set('Ada');
      fixture.detectChanges();

      host.label.set(undefined);
      fixture.detectChanges();

      expect(avatar.getAttribute('aria-hidden')).toBe('true');
      expect(avatar.hasAttribute('role')).toBe(false);
    });
  });

  describe('a picture', () => {
    it('is not drawn when there is none', () => {
      const { photo } = render();

      expect(photo()).toBeNull();
    });

    it.each([null, undefined, ''])('is not drawn for %j', (src) => {
      const { fixture, host, photo } = render();

      host.src.set(src);
      fixture.detectChanges();

      expect(photo()).toBeNull();
    });

    it('is drawn, as decoration of the avatar (it has no text of its own to read), when there is an address', () => {
      const { fixture, host, photo } = render();

      host.src.set('/me.png');
      fixture.detectChanges();

      expect(photo()?.getAttribute('src')).toBe('/me.png');
      expect(photo()?.getAttribute('alt')).toBe('');
    });

    it('leaves the initials showing until it has arrived, so a picture with a clear background does not show them through', () => {
      const { fixture, host, photo, initials } = render();
      host.src.set('/me.png');
      fixture.detectChanges();
      expect(initials().hidden).toBe(false);

      photo()?.dispatchEvent(new Event('load'));
      fixture.detectChanges();

      expect(initials().hidden).toBe(true);
      expect(photo()).not.toBeNull();
    });

    it('is given up when it cannot be loaded, and the initials show', () => {
      const { fixture, host, photo, initials } = render();
      host.src.set('/gone.png');
      fixture.detectChanges();

      photo()?.dispatchEvent(new Event('error'));
      fixture.detectChanges();

      expect(photo()).toBeNull();
      expect(initials().hidden).toBe(false);
      expect(initials().getAttribute('data-initials')).toBe('AL');
    });

    it('gets another chance when the address changes after a failure', () => {
      const { fixture, host, photo, initials } = render();
      host.src.set('/gone.png');
      fixture.detectChanges();
      photo()?.dispatchEvent(new Event('error'));
      fixture.detectChanges();
      expect(photo()).toBeNull();

      host.src.set('/new.png');
      fixture.detectChanges();

      expect(photo()?.getAttribute('src')).toBe('/new.png');
      expect(initials().hidden).toBe(false); // not loaded yet
    });

    it('shows the initials again when the address changes after one had loaded', () => {
      const { fixture, host, photo, initials } = render();
      host.src.set('/one.png');
      fixture.detectChanges();
      photo()?.dispatchEvent(new Event('load'));
      fixture.detectChanges();
      expect(initials().hidden).toBe(true);

      host.src.set('/two.png');
      fixture.detectChanges();

      expect(initials().hidden).toBe(false);
    });

    it('goes when the address is taken away', () => {
      const { fixture, host, photo } = render();
      host.src.set('/me.png');
      fixture.detectChanges();

      host.src.set(null);
      fixture.detectChanges();

      expect(photo()).toBeNull();
    });
  });

  describe('accessibility', () => {
    it('has no violations as decoration', async () => {
      await expectNoAxeViolations(render().element);
    });

    it('has no violations with a label', async () => {
      const { fixture, host, element } = render();
      host.label.set('Signed in as Ada Lovelace');
      fixture.detectChanges();

      await expectNoAxeViolations(element);
    });

    it('has no violations with a picture, labelled', async () => {
      const { fixture, host, photo, element } = render();
      host.src.set('/me.png');
      host.label.set('Ada Lovelace');
      fixture.detectChanges();
      photo()?.dispatchEvent(new Event('load'));
      fixture.detectChanges();

      await expectNoAxeViolations(element);
    });

    it('has no violations in the other sizes and tone', async () => {
      const { fixture, host, element } = render();
      host.size.set('lg');
      host.tone.set('neutral');
      host.label.set('Ada Lovelace');
      fixture.detectChanges();

      await expectNoAxeViolations(element);
    });
  });
});
