import { Component, signal } from '@angular/core';
import { TestBed } from '@angular/core/testing';
import { expectNoAxeViolations } from '../../../../testing/axe';
import { Button } from '../../components/button/button';
import type { DateOnly } from '../../forms/date-picker/dates';
import { Timeline, TimelineDetail } from './timeline';
import type { TimelineEvent } from './timeline-days';

// Moments are made from the parts of the person's own clock, so that the tests say the same in every time zone.
const at = (year: number, month: number, day: number, hours: number, minutes = 0, seconds = 0): string => new Date(year, month - 1, day, hours, minutes, seconds).toISOString();

const EVENTS: readonly TimelineEvent[] = [
  { id: 1, time: at(2026, 12, 10, 13, 30, 12), title: "Closed the financial period 'December 2026'", description: 'Reason: the auditors have signed it off.', actor: 'Ada Lovelace', icon: 'lock', tone: 'warning' },
  { id: 2, time: at(2026, 12, 10, 9, 5), title: "Opened the financial period 'December 2026'", actor: 'Ada Lovelace', icon: 'unlock', tone: 'success' },
  { id: 3, time: at(2026, 12, 9, 17, 0), title: "Created the financial period 'December 2026'", actor: 'Linus Other' },
];

@Component({
  imports: [Timeline, TimelineDetail, Button],
  template: `
    <erp-timeline
      [label]="label()"
      [events]="events()"
      [loading]="loading()"
      [error]="error()"
      [today]="today()"
      [headingLevel]="level()"
      [emptyTitle]="emptyTitle()"
      [emptyDescription]="emptyDescription()"
      (retry)="retries.update((count) => count + 1)"
    >
      @if (withDetail()) {
        <ng-template erpTimelineDetail let-event><span class="mine">Details of {{ event.id }}</span></ng-template>
      }
      @if (withMore()) {
        <erp-button erpTimelineMore (action)="more.update((count) => count + 1)">Older</erp-button>
      }
    </erp-timeline>
  `,
})
class Host {
  readonly label = signal('History of the period');
  readonly events = signal<readonly TimelineEvent[] | null>(EVENTS);
  readonly loading = signal(false);
  readonly error = signal<string | null>(null);
  readonly today = signal<DateOnly | null>('2026-12-10');
  readonly level = signal<2 | 3 | 4>(3);
  readonly emptyTitle = signal<string | undefined>(undefined);
  readonly emptyDescription = signal<string | undefined>(undefined);
  readonly withDetail = signal(false);
  readonly withMore = signal(false);
  readonly retries = signal(0);
  readonly more = signal(0);
}

describe('Timeline', () => {
  function render() {
    const fixture = TestBed.createComponent(Host);
    fixture.detectChanges();
    const element = fixture.nativeElement as HTMLElement;
    const text = (found: Element | null | undefined) => found?.textContent?.replace(/\s+/g, ' ').trim();
    return { fixture, host: fixture.componentInstance, element, text, events: () => [...element.querySelectorAll<HTMLElement>('.event')] };
  }

  describe('days', () => {
    it('has a heading for each day and a list of what happened on it, in the order it was given', () => {
      const { element, text } = render();

      expect([...element.querySelectorAll('.heading')].map((heading) => text(heading))).toEqual(['Today, 10 December 2026', 'Yesterday, 9 December 2026']);
      const lists = [...element.querySelectorAll('ol.events')];
      expect(lists.map((list) => list.querySelectorAll('.event').length)).toEqual([2, 1]);
      expect(lists.map((list) => text(list.querySelector('.title')))).toEqual(["Closed the financial period 'December 2026'", "Created the financial period 'December 2026'"]);
    });

    it('names each list by its heading, and the whole timeline by what it is', () => {
      const { element } = render();

      const headings = [...element.querySelectorAll('.heading')];
      const lists = [...element.querySelectorAll('ol.events')];
      expect(lists.map((list) => list.getAttribute('aria-labelledby'))).toEqual(headings.map((heading) => heading.id));
      expect(element.querySelector('.timeline')?.getAttribute('role')).toBe('group');
      expect(element.querySelector('.timeline')?.getAttribute('aria-label')).toBe('History of the period');
    });

    it('puts the day headings at the level in the outline that it is told', () => {
      const { element, host, fixture } = render();
      expect(element.querySelector('.heading')?.getAttribute('aria-level')).toBe('3');

      host.level.set(4);
      fixture.detectChanges();

      expect(element.querySelector('.heading')?.getAttribute('aria-level')).toBe('4');
    });

    it('says the day in full for a day that is not today or yesterday, and follows what day it is', () => {
      const { element, host, fixture, text } = render();

      host.today.set('2026-12-20');
      fixture.detectChanges();

      expect([...element.querySelectorAll('.heading')].map((heading) => text(heading))).toEqual(['10 December 2026', '9 December 2026']);
    });
  });

  describe('an event', () => {
    it('says what happened, when, in the person\'s own time with seconds, and who did it', () => {
      const { events, text } = render();

      const first = events()[0];
      expect(text(first.querySelector('.title'))).toBe("Closed the financial period 'December 2026'");
      expect(text(first.querySelector('.time'))).toBe('13:30:12');
      expect(first.querySelector('time')?.getAttribute('datetime')).toBe(new Date(2026, 11, 10, 13, 30, 12).toISOString());
      expect(text(first.querySelector('.description'))).toBe('Reason: the auditors have signed it off.');
      expect(text(first.querySelector('.actor'))).toBe('Ada Lovelace');
    });

    it('has no description or actor line when it has none', () => {
      const { events } = render();

      expect(events()[1].querySelector('.description')).toBeNull();
      expect(events()[2].querySelector('.actor')).not.toBeNull();
    });

    it('has a marker with its drawing and its tone, and a dot when it has no drawing', () => {
      const { events } = render();

      expect(events()[0].getAttribute('data-tone')).toBe('warning');
      expect(events()[0].querySelector('.marker erp-icon')).not.toBeNull();
      expect(events()[2].getAttribute('data-tone')).toBe('neutral');
      expect(events()[2].querySelector('.marker .dot')).not.toBeNull();
      expect(events()[0].querySelector('.marker')?.getAttribute('aria-hidden')).toBe('true');
    });

    it('is drawn once for each event id, and keeps its place when the list grows', () => {
      const { fixture, host, events } = render();
      const before = events()[0];

      host.events.set([{ id: 99, time: at(2026, 12, 10, 14), title: 'New' }, ...EVENTS]);
      fixture.detectChanges();

      expect(events()).toHaveLength(4);
      expect(events()[1]).toBe(before);
    });

    it('keeps an event whose time is not one, with no time and under no day', () => {
      const { fixture, host, element, text } = render();

      host.events.set([{ id: 1, time: 'sometime', title: 'Something happened' }]);
      fixture.detectChanges();

      expect(element.querySelector('.heading')).toBeNull();
      expect(element.querySelector('time')).toBeNull();
      expect(text(element.querySelector('.title'))).toBe('Something happened');
      expect(element.querySelector('ol.events')?.getAttribute('aria-label')).toBe('History of the period');
    });
  });

  describe('what the screen adds', () => {
    it('draws what the screen gives for the details of each event, with the event', () => {
      const { fixture, host, events, text } = render();
      host.withDetail.set(true);
      fixture.detectChanges();

      expect(events().map((event) => text(event.querySelector('.detail')))).toEqual(['Details of 1', 'Details of 2', 'Details of 3']);
    });

    it('has no details line when the screen gives no template', () => {
      const { events } = render();

      expect(events()[0].querySelector('.detail')).toBeNull();
    });

    it('has a place under the list for the button that asks for older events, which works', () => {
      const { fixture, host, element } = render();
      host.withMore.set(true);
      fixture.detectChanges();

      (element.querySelector('.more button') as HTMLButtonElement).click();

      expect(host.more()).toBe(1);
    });

    it('takes no room for the place under the list when there is nothing in it', () => {
      const { element } = render();

      expect(element.querySelector('.more')?.children).toHaveLength(0);
      expect(element.querySelector('.more:empty')).not.toBeNull();
    });
  });

  describe('its states', () => {
    it('shows placeholders when it is loading for the first time, which it says once', () => {
      const { fixture, host, element, text } = render();
      host.events.set(null);
      host.loading.set(true);
      fixture.detectChanges();

      expect(element.querySelector('.placeholders')?.getAttribute('aria-hidden')).toBe('true');
      expect(element.querySelectorAll('.placeholder')).toHaveLength(3);
      expect(element.querySelector('.timeline')).toBeNull();
      expect(text(element.querySelector('.status'))).toBe('Loading');
      expect(element.querySelector('erp-empty-state')).toBeNull();
    });

    it('keeps the events it has while it loads again, and says it is busy', () => {
      const { fixture, host, element, events } = render();
      host.loading.set(true);
      fixture.detectChanges();

      expect(events()).toHaveLength(3);
      expect(element.querySelector('.timeline')?.getAttribute('aria-busy')).toBe('true');
      expect(element.querySelector('.placeholders')).toBeNull();
    });

    it('says why it could not be loaded, and tells the screen when Retry is pressed', () => {
      const { fixture, host, element, text } = render();
      host.events.set(null);
      host.error.set('The server cannot be reached.');
      fixture.detectChanges();

      expect(text(element.querySelector('erp-alert'))).toContain('This could not be loaded');
      expect(text(element.querySelector('erp-alert'))).toContain('The server cannot be reached.');
      (element.querySelector('erp-alert button') as HTMLButtonElement).click();
      expect(host.retries()).toBe(1);
      expect(element.querySelector('erp-empty-state')).toBeNull();
    });

    it('says there is nothing when there is nothing, with the words the screen gives', () => {
      const { fixture, host, element, text } = render();
      host.events.set([]);
      fixture.detectChanges();
      expect(text(element.querySelector('erp-empty-state'))).toContain('Nothing here yet');

      host.emptyTitle.set('No history yet');
      host.emptyDescription.set('Nothing has been done to this record.');
      fixture.detectChanges();
      expect(text(element.querySelector('erp-empty-state'))).toContain('No history yet');
      expect(text(element.querySelector('erp-empty-state'))).toContain('Nothing has been done to this record.');
    });

    it('is empty for events that have not come, and does not say there is nothing while it is loading them', () => {
      const { fixture, host, element } = render();
      host.events.set(null);
      host.loading.set(true);
      fixture.detectChanges();
      expect(element.querySelector('erp-empty-state')).toBeNull();

      host.loading.set(false);
      fixture.detectChanges();
      expect(element.querySelector('erp-empty-state')).not.toBeNull();
    });
  });

  describe('accessibility', () => {
    it.each([
      ['with events', (host: Host) => host.withDetail.set(true)],
      ['with more to ask for', (host: Host) => host.withMore.set(true)],
      ['loading', (host: Host) => (host.events.set(null), host.loading.set(true))],
      ['empty', (host: Host) => host.events.set([])],
      ['failed', (host: Host) => (host.events.set(null), host.error.set('It failed.'))],
      ['with an event that has no time', (host: Host) => host.events.set([{ id: 1, time: 'x', title: 'Odd' }])],
    ] as const)('has no violations %s', async (_name, arrange) => {
      const { fixture, host, element } = render();
      arrange(host);
      fixture.detectChanges();

      await expectNoAxeViolations(element);
    });
  });
});
