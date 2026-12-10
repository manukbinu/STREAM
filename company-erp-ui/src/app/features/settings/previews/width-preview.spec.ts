import { TestBed } from '@angular/core/testing';
import { APPEARANCE_STORAGE, ThemeService, type ContentWidth } from '@erp/theme';
import { afterEach, beforeEach } from 'vitest';
import { expectNoAxeViolations } from '../../../../testing/axe';
import { MemoryStorage, clearAppearanceFromPage, settle } from '../../../../testing/settings';
import { WidthPreview } from './width-preview';

describe('WidthPreview', () => {
  beforeEach(() => TestBed.configureTestingModule({ providers: [{ provide: APPEARANCE_STORAGE, useValue: new MemoryStorage() }] }));
  afterEach(clearAppearanceFromPage);

  async function render() {
    const fixture = TestBed.createComponent(WidthPreview);
    fixture.detectChanges();
    await settle();
    const element = fixture.nativeElement as HTMLElement;
    const refresh = async () => {
      fixture.detectChanges();
      await settle();
    };
    return { element, refresh, theme: TestBed.inject(ThemeService) };
  }

  const screen = (element: HTMLElement) => element.querySelector('.screen') as HTMLElement;

  it.each<[ContentWidth, string]>([
    ['narrow', 'at most 64 rem'],
    ['default', 'fills the screen'],
    ['wide', 'at most 100 rem'],
    ['full', 'no limit'],
  ])('says in words how wide a %s page is, and draws it', async (width, words) => {
    const { element, refresh, theme } = await render();

    theme.patch({ layout: { contentWidth: width } });
    await refresh();

    expect(screen(element).getAttribute('data-width')).toBe(width);
    expect(screen(element).getAttribute('aria-label')).toContain(words);
    expect(element.querySelector('.note')?.textContent).toContain(words);
  });

  it('has nothing an accessibility check can fault', async () => {
    const { element } = await render();

    await expectNoAxeViolations(element);
  });
});
