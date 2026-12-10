import { TestBed } from '@angular/core/testing';
import { expectNoAxeViolations } from '../../../testing/axe';
import { headingText, textOf } from '../../../testing/dom';
import { DashboardPage } from './dashboard';

describe('DashboardPage', () => {
  it('says the dashboard is coming soon', async () => {
    const fixture = TestBed.createComponent(DashboardPage);
    fixture.detectChanges();
    const element = fixture.nativeElement as HTMLElement;

    expect(headingText(element)).toBe('Dashboard');
    expect(textOf(element)).toContain('Coming soon');
    await expectNoAxeViolations(element);
  });
});
