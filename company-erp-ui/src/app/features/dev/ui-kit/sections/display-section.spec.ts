import { TestBed } from '@angular/core/testing';
import { expectNoAxeViolations } from '../../../../../testing/axe';
import { KitDisplaySection } from './display-section';

describe('KitDisplaySection', () => {
  function render() {
    const fixture = TestBed.createComponent(KitDisplaySection);
    fixture.detectChanges();
    const element = fixture.nativeElement as HTMLElement;
    const all = (selector: string) => [...element.querySelectorAll<HTMLElement>(selector)];
    const button = (text: string) => all('button').find((found) => found.textContent?.trim() === text) as HTMLButtonElement;
    return { fixture, element, all, button };
  }

  it('shows the status badge in every tone', () => {
    const { all } = render();

    expect(new Set(all('erp-card erp-status-badge').map((badge) => badge.getAttribute('data-tone')))).toEqual(
      new Set(['neutral', 'success', 'warning', 'danger', 'info']),
    );
  });

  it('shows the awkward names, each with the initials it gets', () => {
    const { all } = render();

    expect(all('.person__result').map((result) => result.textContent)).toEqual(['AL', 'AK', 'AD', 'X', 'ES', 'ÉZ', '山太', 'AU', 'AD', '?']);
  });

  it('gives up a picture that cannot be loaded, and shows the initials instead', () => {
    const { fixture, all } = render();
    const missing = all('erp-avatar').find((avatar) => avatar.querySelector('img')?.getAttribute('src')?.startsWith('data:image/png')) as HTMLElement;
    expect(missing).toBeDefined();

    missing.querySelector('img')?.dispatchEvent(new Event('error'));
    fixture.detectChanges();

    expect(missing.querySelector('img')).toBeNull();
    expect(missing.querySelector('.initials')?.getAttribute('data-initials')).toBe('AL');
  });

  it('shows one placeholder page and one error page for each kind', () => {
    const { all } = render();

    expect(all('erp-placeholder-page')).toHaveLength(1);
    expect(all('erp-error-page .heading').map((heading) => heading.textContent?.trim())).toEqual([
      'Page not found',
      'Not allowed',
      'Something went wrong',
      'You are offline',
      'Company not found',
    ]);
  });

  describe('the permission demonstration', () => {
    const cases = (all: (selector: string) => HTMLElement[]) => all('.permission-case').map((found) => found.querySelector('.permission-case__result')?.textContent?.trim());

    it('starts with a person who may do nothing: the button is gone, and the else templates show', () => {
      const { all } = render();

      expect(all('.permission-case erp-export-button')).toHaveLength(0);
      expect(cases(all)).toEqual(['', 'You cannot export', 'Orders: neither', 'Orders: not both']);
    });

    it('shows the button, and the other answer, as soon as the permission is given, and takes them away again', () => {
      const { fixture, all, button } = render();

      button('The person may export').click();
      fixture.detectChanges();
      expect(all('.permission-case erp-export-button')).toHaveLength(1);
      expect(cases(all)[1]).toBe('You can export');

      button('The person may export').click();
      fixture.detectChanges();
      expect(all('.permission-case erp-export-button')).toHaveLength(0);
      expect(cases(all)[1]).toBe('You cannot export');
    });

    it('needs one of the two permissions in "any" mode, and both in "all" mode', () => {
      const { fixture, all, button } = render();

      button('The person may view orders').click();
      fixture.detectChanges();
      expect(cases(all).slice(2)).toEqual(['Orders: one of the two', 'Orders: not both']);

      button('The person may approve orders').click();
      fixture.detectChanges();
      expect(cases(all).slice(2)).toEqual(['Orders: one of the two', 'Orders: both']);

      button('The person may view orders').click();
      fixture.detectChanges();
      expect(cases(all).slice(2)).toEqual(['Orders: one of the two', 'Orders: not both']);
    });

    it('shows which permissions are on, on the switches themselves', () => {
      const { fixture, button } = render();
      expect(button('The person may export').getAttribute('aria-pressed')).toBe('false');

      button('The person may export').click();
      fixture.detectChanges();

      expect(button('The person may export').getAttribute('aria-pressed')).toBe('true');
    });
  });

  it('has no accessibility violations', async () => {
    await expectNoAxeViolations(render().element);
  });

  it('has no accessibility violations with every permission given', async () => {
    const { fixture, element, button } = render();
    for (const text of ['The person may export', 'The person may view orders', 'The person may approve orders']) {
      button(text).click();
    }
    fixture.detectChanges();

    await expectNoAxeViolations(element);
  });
});
