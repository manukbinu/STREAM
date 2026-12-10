import { TestBed } from '@angular/core/testing';
import { ApiError } from '@erp/core';
import { Subject, of, throwError } from 'rxjs';
import { beforeEach, vi } from 'vitest';
import { expectNoAxeViolations } from '../../../../testing/axe';
import { activityDetail, activityItem, activityPage, at } from '../../../../testing/activity';
import { buttonByName, textOf } from '../../../../testing/dom';
import { ActivityLogApi } from './activity-log-api';
import type { ActivityPage } from './activity-models';
import { UserActivityTab, userEvent } from './user-activity-tab';

const NEWEST = activityItem({ id: 30, activityDateTime: at(2026, 12, 10, 11, 0, 0), activityType: 'Create', actionDescription: "Created User 'grace'", entity: 'User', recordId: '9' });
const MIDDLE = activityItem({ id: 20, activityDateTime: at(2026, 12, 9, 10, 0, 0), activityType: 'ChangeActiveBranch', actionDescription: "Changed the working context from 'Northwind' / 'Head office' to 'Northwind' / 'Marina'", entity: 'UserWorkingContext', recordId: '5' });
const OLDEST = activityItem({ id: 10, activityDateTime: at(2026, 12, 8, 9, 0, 0), activityType: 'Login', actionDescription: 'Signed in', entity: null, recordId: null });

describe('UserActivityTab', () => {
  const userActivity = vi.fn();
  const get = vi.fn();

  beforeEach(() => {
    userActivity.mockReset().mockReturnValue(of(activityPage([NEWEST, MIDDLE], { older: 'older-cursor' })));
    get.mockReset().mockReturnValue(of(activityDetail({ id: 30 })));
    TestBed.configureTestingModule({ providers: [{ provide: ActivityLogApi, useValue: { userActivity, get } }] });
  });

  async function render() {
    const fixture = TestBed.createComponent(UserActivityTab);
    fixture.componentRef.setInput('userId', 7);
    fixture.componentRef.setInput('userName', 'Ada Lovelace');
    fixture.detectChanges();
    await fixture.whenStable();
    fixture.detectChanges();
    const element = fixture.nativeElement as HTMLElement;
    const events = () => [...element.querySelectorAll<HTMLElement>('.event')];
    return { fixture, element, events };
  }

  it('is named for the person, and says what it is', async () => {
    const { element } = await render();

    expect(textOf(element.querySelector('.heading') as Element)).toBe('What Ada Lovelace did');
    expect(textOf(element)).toContain('Everything they did on the platform, newest first.');
  });

  it('reads the newest page of what the person did when it is made, and not before', async () => {
    expect(userActivity).not.toHaveBeenCalled();

    await render();

    expect(userActivity).toHaveBeenCalledExactlyOnceWith(7, { limit: 25 });
  });

  it('shows each thing they did, newest first, a day at a time, with the record it was about', async () => {
    const { events, element } = await render();

    expect(events().map((event) => textOf(event.querySelector('.title') as Element))).toEqual(["Created User 'grace'", "Changed the working context from 'Northwind' / 'Head office' to 'Northwind' / 'Marina'"]);
    expect(textOf(events()[0].querySelector('.description') as Element)).toBe('User #9');
    expect(textOf(events()[1].querySelector('.description') as Element)).toBe('User working context #5');
    expect(element.querySelectorAll('.heading').length).toBeGreaterThan(1);
    expect(events()[0].querySelector('.actor')).toBeNull();
  });

  it('puts the older entries after the ones that are shown when "Older" is pressed, and goes when there are no more', async () => {
    userActivity.mockReturnValueOnce(of(activityPage([NEWEST, MIDDLE], { older: 'older-cursor' }))).mockReturnValue(of(activityPage([OLDEST])));
    const { fixture, element, events } = await render();

    buttonByName(element, 'Older').click();
    await vi.waitFor(() => expect(userActivity).toHaveBeenCalledWith(7, { limit: 25, before: 'older-cursor' }));
    await fixture.whenStable();
    fixture.detectChanges();

    expect(events().map((event) => textOf(event.querySelector('.title') as Element))).toEqual(["Created User 'grace'", expect.stringContaining('Changed the working context'), 'Signed in']);
    expect(() => buttonByName(element, 'Older')).toThrow();
  });

  it('shows an entry once when the older page holds one that is on screen already, as an entry delivered late can make it do', async () => {
    userActivity.mockReturnValueOnce(of(activityPage([NEWEST, MIDDLE], { older: 'older-cursor' }))).mockReturnValue(of(activityPage([MIDDLE, OLDEST])));
    const { fixture, element, events } = await render();

    buttonByName(element, 'Older').click();
    await vi.waitFor(() => expect(userActivity).toHaveBeenCalledTimes(2));
    await fixture.whenStable();
    fixture.detectChanges();

    expect(events().map((event) => textOf(event.querySelector('.title') as Element))).toEqual(["Created User 'grace'", expect.stringContaining('Changed the working context'), 'Signed in']);
  });

  it('is not offered "Older" when there is nothing older', async () => {
    userActivity.mockReturnValue(of(activityPage([OLDEST])));
    const { element } = await render();

    expect(() => buttonByName(element, 'Older')).toThrow();
  });

  it('keeps what it has and says why when the older entries cannot be had, and lets the person try again', async () => {
    userActivity.mockReturnValueOnce(of(activityPage([NEWEST], { older: 'older-cursor' }))).mockReturnValueOnce(throwError(() => new ApiError(0, 'network_error', 'The server cannot be reached.'))).mockReturnValue(of(activityPage([OLDEST])));
    const { fixture, element, events } = await render();

    buttonByName(element, 'Older').click();
    await vi.waitFor(() => expect(textOf(element)).toContain('The older entries could not be loaded'));
    expect(textOf(element)).toContain('The server cannot be reached.');
    expect(events()).toHaveLength(1);

    buttonByName(element, 'Older').click();
    await vi.waitFor(() => expect(events()).toHaveLength(2));
    await fixture.whenStable();
    expect(textOf(element)).not.toContain('The older entries could not be loaded');
  });

  it('reads the newest page again, in place of what is shown, when Refresh is pressed', async () => {
    userActivity.mockReturnValueOnce(of(activityPage([NEWEST], { older: 'o' }))).mockReturnValue(of(activityPage([OLDEST])));
    const { fixture, element, events } = await render();

    buttonByName(element, 'Refresh').click();
    await vi.waitFor(() => expect(userActivity).toHaveBeenCalledTimes(2));
    await fixture.whenStable();
    fixture.detectChanges();

    expect(events().map((event) => textOf(event.querySelector('.title') as Element))).toEqual(['Signed in']);
  });

  it('says it is loading while the first page is on its way, and switches Refresh off meanwhile', async () => {
    userActivity.mockReturnValue(new Subject<ActivityPage>());
    const { fixture, element } = await render();
    fixture.detectChanges();

    expect(element.querySelector('.placeholders')).not.toBeNull();
    expect(buttonByName(element, 'Refresh').disabled).toBe(true);
  });

  it('says why in the server\'s words when the first page cannot be had, and tries again', async () => {
    userActivity.mockReturnValueOnce(throwError(() => new ApiError(403, 'forbidden', 'You do not have permission to do this.'))).mockReturnValue(of(activityPage([NEWEST])));
    const { fixture, element, events } = await render();

    expect(textOf(element)).toContain('You do not have permission to do this.');
    buttonByName(element, 'Retry').click();
    await vi.waitFor(() => expect(events()).toHaveLength(1));
    await fixture.whenStable();
  });

  it('says that the person has done nothing, when so', async () => {
    userActivity.mockReturnValue(of(activityPage([])));
    const { element } = await render();

    expect(textOf(element)).toContain('Ada Lovelace has not done anything yet');
  });

  it('shows what an entry changed, in place, when "Show changes" is pressed under it', async () => {
    const { fixture, element, events } = await render();

    buttonByName(events()[0], 'Show changes').click();
    await vi.waitFor(() => expect(get).toHaveBeenCalledExactlyOnceWith(30));
    await fixture.whenStable();
    fixture.detectChanges();

    expect(element.querySelector('erp-diff-viewer')).not.toBeNull();
  });

  describe('an entry as an event', () => {
    it('has what happened as its title, and the kind of record with its number as its description', () => {
      expect(userEvent(NEWEST)).toMatchObject({ id: 30, title: "Created User 'grace'", description: 'User #9' });
    });

    it('has no description for an entry that is not about a record', () => {
      expect(userEvent(OLDEST).description).toBeUndefined();
    });
  });

  it('has nothing an accessibility check can fault', async () => {
    const { element } = await render();

    await expectNoAxeViolations(element);
  });
});
