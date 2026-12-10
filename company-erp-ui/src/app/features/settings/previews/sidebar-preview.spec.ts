import { TestBed } from '@angular/core/testing';
import { APPEARANCE_STORAGE, ThemeService } from '@erp/theme';
import { afterEach, beforeEach } from 'vitest';
import { expectNoAxeViolations } from '../../../../testing/axe';
import { MemoryStorage, clearAppearanceFromPage, settle } from '../../../../testing/settings';
import { SidebarPreview } from './sidebar-preview';

describe('SidebarPreview', () => {
  beforeEach(() => TestBed.configureTestingModule({ providers: [{ provide: APPEARANCE_STORAGE, useValue: new MemoryStorage() }] }));
  afterEach(clearAppearanceFromPage);

  async function render() {
    const fixture = TestBed.createComponent(SidebarPreview);
    fixture.detectChanges();
    await settle();
    const element = fixture.nativeElement as HTMLElement;
    const refresh = async () => {
      fixture.detectChanges();
      await settle();
    };
    return { element, refresh, theme: TestBed.inject(ThemeService) };
  }

  const window = (element: HTMLElement) => element.querySelector('.window') as HTMLElement;
  const group = (element: HTMLElement) => element.querySelector('[role="group"]') as HTMLElement;

  it('draws the menu beside the page, with its names, at the start, as it is by default', async () => {
    const { element } = await render();

    expect(window(element).getAttribute('data-state')).toBe('expanded');
    expect(window(element).getAttribute('data-side')).toBe('start');
    expect(group(element).getAttribute('aria-label')).toBe('Preview of the menu: expanded, at the start, glass');
    expect(element.querySelector('.menu')?.textContent).toContain('Companies');
    expect(element.textContent).toContain('The menu is beside the page, with its names. It is at the start of the page.');
  });

  it('draws a narrow column of icons when the menu is collapsed', async () => {
    const { element, refresh, theme } = await render();

    theme.patch({ sidebar: { state: 'collapsed' } });
    await refresh();

    expect(window(element).getAttribute('data-state')).toBe('collapsed');
    expect(element.textContent).toContain('The menu is a narrow column of icons.');
  });

  it('draws the menu over the page, and a button to open it on the page, when it is hidden until opened', async () => {
    const { element, refresh, theme } = await render();
    expect(element.querySelector('.bar erp-icon')).toBeNull();

    theme.patch({ sidebar: { state: 'overlay' } });
    await refresh();

    expect(window(element).getAttribute('data-state')).toBe('overlay');
    expect(element.querySelector('.bar erp-icon')).not.toBeNull();
    expect(element.textContent).toContain('hidden until it is opened');
  });

  it('puts the menu at the end, and says so, and glass or solid', async () => {
    const { element, refresh, theme } = await render();

    theme.patch({ sidebar: { position: 'end', style: 'solid' } });
    await refresh();

    expect(window(element).getAttribute('data-side')).toBe('end');
    expect(group(element).getAttribute('aria-label')).toBe('Preview of the menu: expanded, at the end, solid');
    expect(element.textContent).toContain('It is at the end of the page.');
  });

  it('is only a picture: nothing in it can be reached or read out', async () => {
    const { element } = await render();

    expect(window(element).getAttribute('aria-hidden')).toBe('true');
    expect(window(element).querySelector('button, a, input, [tabindex]')).toBeNull();
  });

  it('has nothing an accessibility check can fault, in any state', async () => {
    const { element, refresh, theme } = await render();
    await expectNoAxeViolations(element);

    for (const state of ['collapsed', 'overlay'] as const) {
      theme.patch({ sidebar: { state, position: 'end' } });
      await refresh();
      await expectNoAxeViolations(element);
    }
  });
});
