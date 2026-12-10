import { Component, signal } from '@angular/core';
import { TestBed } from '@angular/core/testing';
import { APPEARANCE_STORAGE, ThemeService } from '@erp/theme';
import { afterEach, beforeEach } from 'vitest';
import { expectNoAxeViolations } from '../../../../testing/axe';
import { MemoryStorage, clearAppearanceFromPage, settle } from '../../../../testing/settings';
import { SignInPreview } from './sign-in-preview';

@Component({
  imports: [SignInPreview],
  template: `
    <erp-sign-in-preview
      [headline]="headline()"
      [message]="message()"
      [accentColor]="accent()"
      [backgroundColor]="background()"
      [logoUrl]="logo()"
      [backgroundUrl]="picture()"
    />
  `,
})
class Host {
  readonly headline = signal<string | null>(null);
  readonly message = signal<string | null>(null);
  readonly accent = signal<string | null>(null);
  readonly background = signal<string | null>(null);
  readonly logo = signal<string | null>(null);
  readonly picture = signal<string | null>(null);
}

describe('SignInPreview', () => {
  beforeEach(() => TestBed.configureTestingModule({ providers: [{ provide: APPEARANCE_STORAGE, useValue: new MemoryStorage() }] }));
  afterEach(clearAppearanceFromPage);

  async function render() {
    const fixture = TestBed.createComponent(Host);
    fixture.detectChanges();
    await settle();
    const element = fixture.nativeElement as HTMLElement;
    const refresh = async () => {
      fixture.detectChanges();
      await settle();
    };
    return { host: fixture.componentInstance, element, refresh, screen: () => element.querySelector('.screen') as HTMLElement, card: () => element.querySelector('.card') as HTMLElement };
  }

  it('is the sign-in page with nothing said: the product and no company name, Welcome back, and what to type', async () => {
    const { card, screen } = await render();

    expect(card().textContent).toContain('Quadfarm ERP');
    expect(card().textContent).not.toContain('Northwind Traders');
    expect(card().querySelector('.heading')?.textContent).toBe('Welcome back');
    expect(card().textContent).toContain('Sign in with your work email or username.');
    expect(card().querySelector('p.message')).toBeNull();
    expect(card().querySelector('.brand .mark')).not.toBeNull();
    expect(screen().hasAttribute('data-theme')).toBe(false);
    expect(screen().hasAttribute('data-custom')).toBe(false);
  });

  it('says the headline and the message, with the lines of the message', async () => {
    const { host, card, refresh } = await render();

    host.headline.set('Welcome to Northwind');
    host.message.set('One\nTwo');
    await refresh();

    expect(card().querySelector('.heading')?.textContent).toBe('Welcome to Northwind');
    expect(card().querySelector('p.message')?.textContent).toBe('One\nTwo');
  });

  it('shows the logo in a slot of its own, and the background picture behind the card, with a dimming layer', async () => {
    const { host, card, screen, refresh } = await render();

    host.logo.set('/api/v1/public/media/7');
    host.picture.set('/api/v1/public/media/8');
    await refresh();

    const logo = card().querySelector('.brand .logo img') as HTMLImageElement;
    expect(logo.getAttribute('src')).toBe('/api/v1/public/media/7');
    expect(card().querySelector('.brand .mark')).toBeNull();
    expect(screen().querySelector('img.backdrop')?.getAttribute('src')).toBe('/api/v1/public/media/8');
    expect(screen().querySelector('.scrim')).not.toBeNull();
    expect(screen().hasAttribute('data-custom')).toBe(true);
  });

  it('is a region of the theme in force, with the tones the engine derives from the accent, and the colour behind the card', async () => {
    const { host, screen, refresh } = await render();

    host.accent.set('#7c3aed');
    host.background.set('#f4efe6');
    await refresh();

    expect(screen().getAttribute('data-theme')).toBe(TestBed.inject(ThemeService).resolvedTheme());
    expect(screen().style.getPropertyValue('--erp-seed-primary-light-fill')).toMatch(/^#[0-9a-f]{6}$/);
    expect(screen().style.getPropertyValue('--erp-seed-primary-dark-on')).toMatch(/^#[0-9a-f]{6}$/);
    expect(screen().style.backgroundColor).toBe('rgb(244, 239, 230)');
    expect(document.documentElement.style.getPropertyValue('--erp-seed-primary-light-fill')).toBe('');
  });

  it('follows the theme, light or dark', async () => {
    const { host, screen, refresh } = await render();
    host.accent.set('#7c3aed');
    await refresh();

    TestBed.inject(ThemeService).setMode('dark');
    await refresh();

    expect(screen().getAttribute('data-theme')).toBe('dark');
  });

  it('shows the product panel beside the sign-in side, unchanged whatever the organization chose', async () => {
    const { host, element, screen, refresh } = await render();

    host.accent.set('#7c3aed');
    host.background.set('#f4efe6');
    await refresh();
    const product = element.querySelector('.window > .product') as HTMLElement;

    expect(product.querySelector('img')?.getAttribute('src')).toBe('brand/quadfarm-icon.svg');
    expect(product.getAttribute('style')).toBeNull();
    expect(screen().contains(product)).toBe(false);
  });

  it('is only a picture: nothing in it can be reached, and a screen reader is not told of it', async () => {
    const { card } = await render();

    expect(card().hasAttribute('inert')).toBe(true);
    expect(card().getAttribute('aria-hidden')).toBe('true');
  });

  it('has nothing an accessibility check can fault, with a colour and a picture behind the card', async () => {
    const { host, element, refresh } = await render();
    await expectNoAxeViolations(element);

    host.headline.set('Welcome');
    host.message.set('Hello');
    host.accent.set('#fde047');
    host.background.set('#0f2a22');
    host.logo.set('/api/v1/public/media/7');
    host.picture.set('/api/v1/public/media/8');
    await refresh();
    await expectNoAxeViolations(element);
  });
});
