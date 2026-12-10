import { TestBed } from '@angular/core/testing';
import { APPEARANCE_STORAGE } from '@erp/theme';
import { afterEach, beforeEach } from 'vitest';
import { expectNoAxeViolations } from '../../../../testing/axe';
import { MemoryStorage, clearAppearanceFromPage, settle } from '../../../../testing/settings';
import { AppearanceSample } from './appearance-sample';

describe('AppearanceSample', () => {
  beforeEach(() => TestBed.configureTestingModule({ providers: [{ provide: APPEARANCE_STORAGE, useValue: new MemoryStorage() }] }));
  afterEach(clearAppearanceFromPage);

  async function render() {
    const fixture = TestBed.createComponent(AppearanceSample);
    fixture.detectChanges();
    await settle();
    return fixture.nativeElement as HTMLElement;
  }

  it('is made of the things a screen is made of, so that every choice is seen on what it changes', async () => {
    const element = await render();

    expect([...element.querySelectorAll('erp-button')].map((button) => button.textContent?.trim()).filter(Boolean)).toEqual(['Primary', 'Secondary', 'Ghost', 'Danger']);
    expect([...element.querySelectorAll('erp-status-badge')].map((badge) => badge.textContent?.trim())).toEqual(['Active', 'Pending', 'Rejected', 'Draft', 'Inactive', 'Secondary', 'Accent']);
    expect(element.querySelector('erp-text-input input')).not.toBeNull();
    expect(element.querySelector('erp-alert')).not.toBeNull();
    expect(element.querySelectorAll('tbody tr')).toHaveLength(4);
  });

  it('has nothing an accessibility check can fault', async () => {
    await expectNoAxeViolations(await render());
  });
});
