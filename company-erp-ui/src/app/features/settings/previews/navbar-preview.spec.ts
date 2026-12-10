import { TestBed } from '@angular/core/testing';
import { APPEARANCE_STORAGE, ThemeService } from '@erp/theme';
import { afterEach, beforeEach } from 'vitest';
import { expectNoAxeViolations } from '../../../../testing/axe';
import { MemoryStorage, clearAppearanceFromPage, settle } from '../../../../testing/settings';
import { NavbarPreview } from './navbar-preview';

describe('NavbarPreview', () => {
  beforeEach(() => TestBed.configureTestingModule({ providers: [{ provide: APPEARANCE_STORAGE, useValue: new MemoryStorage() }] }));
  afterEach(clearAppearanceFromPage);

  async function render() {
    const fixture = TestBed.createComponent(NavbarPreview);
    fixture.detectChanges();
    await settle();
    const element = fixture.nativeElement as HTMLElement;
    const refresh = async () => {
      fixture.detectChanges();
      await settle();
    };
    return { element, refresh, theme: TestBed.inject(ThemeService) };
  }

  const group = (element: HTMLElement) => element.querySelector('[role="group"]') as HTMLElement;
  const regions = (element: HTMLElement) => [...element.querySelectorAll<HTMLElement>('[role="region"]')];

  it('draws the top bar the way the person has it, and says so in words', async () => {
    const { element, refresh, theme } = await render();
    expect(group(element).getAttribute('aria-label')).toBe('Preview of the top bar: default, glass, stays in view');

    theme.patch({ navbar: { height: 'tall', style: 'solid', position: 'scrolling' } });
    await refresh();

    expect(group(element).getAttribute('aria-label')).toBe('Preview of the top bar: tall, solid, scrolls away');
  });

  it('has a page under a bar that stays, which is what scrolls, and the keyboard can reach it', async () => {
    const { element } = await render();
    const [region] = regions(element);

    expect(regions(element)).toHaveLength(1);
    expect(region.classList.contains('content')).toBe(true);
    expect(region.getAttribute('tabindex')).toBe('0');
    expect(element.querySelector('.window')?.getAttribute('data-position')).toBe('fixed');
    expect(element.textContent).toContain('The top bar stays in view while the page scrolls.');
  });

  it('scrolls the bar away with the page when the person chose that, and then the whole window is what the keyboard reaches', async () => {
    const { element, refresh, theme } = await render();

    theme.patch({ navbar: { position: 'scrolling' } });
    await refresh();

    expect(regions(element)).toHaveLength(1);
    expect(regions(element)[0].classList.contains('window')).toBe(true);
    expect(regions(element)[0].getAttribute('tabindex')).toBe('0');
    expect(element.querySelector('.content')?.hasAttribute('tabindex')).toBe(false);
    expect(element.textContent).toContain('The top bar scrolls away with the page.');
  });

  it('describes the region that scrolls by what it shows', async () => {
    const { element } = await render();
    const [region] = regions(element);

    expect(region.getAttribute('aria-describedby')).toBe(element.querySelector('.note')?.id);
    expect(region.getAttribute('aria-label')).toBe('Page to scroll');
  });

  it('has nothing an accessibility check can fault, whichever way the bar goes', async () => {
    const { element, refresh, theme } = await render();
    await expectNoAxeViolations(element);

    theme.patch({ navbar: { position: 'scrolling', height: 'compact', style: 'solid' } });
    await refresh();
    await expectNoAxeViolations(element);
  });
});
