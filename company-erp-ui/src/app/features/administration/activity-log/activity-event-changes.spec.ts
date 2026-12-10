import { TestBed } from '@angular/core/testing';
import { ApiError } from '@erp/core';
import { Subject, of, throwError } from 'rxjs';
import { beforeEach, vi } from 'vitest';
import { expectNoAxeViolations } from '../../../../testing/axe';
import { activityDetail } from '../../../../testing/activity';
import { ActivityEventChanges } from './activity-event-changes';
import { ActivityLogApi } from './activity-log-api';
import type { ActivityDetail } from './activity-models';

describe('ActivityEventChanges', () => {
  const get = vi.fn();

  beforeEach(() => {
    get.mockReset();
    TestBed.configureTestingModule({ providers: [{ provide: ActivityLogApi, useValue: { get } }] });
  });

  function render() {
    const fixture = TestBed.createComponent(ActivityEventChanges);
    fixture.componentRef.setInput('id', 1001);
    fixture.detectChanges();
    const element = fixture.nativeElement as HTMLElement;
    const button = () => element.querySelector('button') as HTMLButtonElement;
    const text = () => element.textContent?.replace(/\s+/g, ' ').trim();
    const press = async () => {
      button().click();
      fixture.detectChanges();
      await fixture.whenStable();
      fixture.detectChanges();
    };
    return { fixture, element, button, text, press };
  }

  it('asks for nothing until the person asks to see the changes', () => {
    const { button } = render();

    expect(get).not.toHaveBeenCalled();
    expect(button().textContent?.trim()).toBe('Show changes');
  });

  it('asks the server for the entry when "Show changes" is pressed, and shows what it changed', async () => {
    get.mockReturnValue(of(activityDetail()));
    const { element, button, press, text } = render();

    await press();

    expect(get).toHaveBeenCalledExactlyOnceWith(1001);
    expect(button().textContent?.trim()).toBe('Hide changes');
    expect(element.querySelector('erp-diff-viewer')).not.toBeNull();
    expect(text()).toContain('Accounts@northwind.test'.toLowerCase());
  });

  it('puts the changes away with "Hide changes", and brings them back without asking the server again', async () => {
    get.mockReturnValue(of(activityDetail()));
    const { element, button, press } = render();
    await press();

    await press();
    expect(element.querySelector('erp-diff-viewer')).toBeNull();
    expect(button().textContent?.trim()).toBe('Show changes');

    await press();
    expect(element.querySelector('erp-diff-viewer')).not.toBeNull();
    expect(get).toHaveBeenCalledTimes(1);
  });

  it('says it is busy while it waits, with a placeholder where the changes will be', async () => {
    const answer = new Subject<ActivityDetail>();
    get.mockReturnValue(answer);
    const { fixture, element, press } = render();

    await press();

    expect(element.querySelector('.changes')?.getAttribute('aria-busy')).toBe('true');
    expect(element.querySelector('[role="status"]')?.textContent).toBe('Loading');
    expect(element.querySelector('erp-skeleton')).not.toBeNull();

    answer.next(activityDetail());
    await fixture.whenStable();
    fixture.detectChanges();
    expect(element.querySelector('erp-skeleton')).toBeNull();
    expect(element.querySelector('.changes')?.hasAttribute('aria-busy')).toBe(false);
  });

  it('says in the server\'s words why the changes could not be had, and tries again', async () => {
    get.mockReturnValueOnce(throwError(() => new ApiError(404, 'activity.not_found', 'That entry no longer exists, or you may not open it.'))).mockReturnValue(of(activityDetail()));
    const { fixture, element, press } = render();

    await press();
    expect(element.querySelector('erp-alert')?.textContent).toContain('That entry no longer exists, or you may not open it.');

    (element.querySelector('erp-alert button') as HTMLButtonElement).click();
    await vi.waitFor(() => expect(get).toHaveBeenCalledTimes(2));
    await fixture.whenStable();
    fixture.detectChanges();

    expect(element.querySelector('erp-alert')).toBeNull();
    expect(element.querySelector('erp-diff-viewer')).not.toBeNull();
  });

  it('has no accessibility violations shut, open, and failed', async () => {
    get.mockReturnValueOnce(throwError(() => new ApiError(500, 'internal_error', 'Something went wrong on our side.'))).mockReturnValue(of(activityDetail()));
    const { element, press } = render();
    await expectNoAxeViolations(element);

    await press();
    await expectNoAxeViolations(element);

    (element.querySelector('erp-alert button') as HTMLButtonElement).click();
    await vi.waitFor(() => expect(get).toHaveBeenCalledTimes(2));
    await expectNoAxeViolations(element);
  });
});
