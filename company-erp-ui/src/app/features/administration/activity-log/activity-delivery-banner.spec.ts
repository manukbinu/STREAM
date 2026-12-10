import { TestBed } from '@angular/core/testing';
import { Subject, of, throwError } from 'rxjs';
import { afterEach, beforeEach, vi } from 'vitest';
import { expectNoAxeViolations } from '../../../../testing/axe';
import { ActivityDeliveryBanner } from './activity-delivery-banner';
import { ActivityLogApi } from './activity-log-api';
import type { ActivitySource } from './activity-models';

const source = (overrides: Partial<ActivitySource> = {}): ActivitySource => ({
  service: 'identity',
  pending: 12,
  parked: 0,
  oldestPendingSeconds: 500,
  lastEventAt: null,
  reportedAt: '2026-12-10T09:30:00Z',
  behind: true,
  ...overrides,
});

describe('ActivityDeliveryBanner', () => {
  const sources = vi.fn();

  beforeEach(() => {
    sources.mockReset();
    TestBed.configureTestingModule({ providers: [{ provide: ActivityLogApi, useValue: { sources } }] });
  });

  afterEach(() => vi.useRealTimers());

  async function render() {
    const fixture = TestBed.createComponent(ActivityDeliveryBanner);
    fixture.detectChanges();
    await vi.waitFor(() => expect(sources).toHaveBeenCalled());
    await fixture.whenStable();
    fixture.detectChanges();
    return { fixture, element: fixture.nativeElement as HTMLElement, alerts: () => [...(fixture.nativeElement as HTMLElement).querySelectorAll('erp-alert')] };
  }

  it('says what a service that is behind has waiting, as a warning', async () => {
    sources.mockReturnValue(of([source()]));
    const { alerts } = await render();

    expect(alerts()).toHaveLength(1);
    expect(alerts()[0].textContent).toContain('Identity has 12 events waiting (the oldest 8 minutes old). They will appear here when they arrive.');
    expect(alerts()[0].querySelector('[role="alert"]')?.getAttribute('data-tone')).toBe('warning');
  });

  it('has one warning, with a sentence for each service that is late, and none for one that is not', async () => {
    sources.mockReturnValue(of([source(), source({ service: 'audit', behind: false }), source({ service: 'administration', pending: 0, parked: 2, oldestPendingSeconds: null })]));
    const { alerts } = await render();

    expect(alerts()).toHaveLength(1);
    expect([...alerts()[0].querySelectorAll('.notice')].map((notice) => notice.textContent)).toEqual([
      expect.stringContaining('Identity has 12 events waiting'),
      expect.stringContaining('Administration could not deliver 2 events'),
    ]);
  });

  it('shows nothing while every service is up to date, and takes no room', async () => {
    sources.mockReturnValue(of([source({ behind: false })]));
    const { element, alerts } = await render();

    expect(alerts()).toHaveLength(0);
    expect(element.children).toHaveLength(0);
  });

  it('shows nothing when the answer cannot be had: the list says what it needs to about its own trouble', async () => {
    sources.mockReturnValue(throwError(() => new Error('The server is away.')));
    const { alerts } = await render();

    expect(alerts()).toHaveLength(0);
  });

  it('looks again when it is asked to, and drops the warning when the backlog is gone', async () => {
    sources.mockReturnValueOnce(of([source()])).mockReturnValue(of([source({ behind: false, pending: 0 })]));
    const { fixture, alerts } = await render();
    expect(alerts()).toHaveLength(1);

    fixture.componentInstance.reload();
    await vi.waitFor(() => expect(sources).toHaveBeenCalledTimes(2));
    await fixture.whenStable();
    fixture.detectChanges();

    expect(alerts()).toHaveLength(0);
  });

  it('keeps the warning it has while it looks again', async () => {
    const second = new Subject<readonly ActivitySource[]>();
    sources.mockReturnValueOnce(of([source()])).mockReturnValue(second);
    const { fixture, alerts } = await render();

    fixture.componentInstance.reload();
    fixture.detectChanges();

    expect(alerts()).toHaveLength(1);
  });

  it('looks again once a minute, and stops when it has gone', async () => {
    vi.useFakeTimers();
    sources.mockReturnValue(of([source()]));
    const fixture = TestBed.createComponent(ActivityDeliveryBanner);
    fixture.detectChanges();
    await vi.advanceTimersByTimeAsync(0);
    const first = sources.mock.calls.length;

    await vi.advanceTimersByTimeAsync(60_000);
    fixture.detectChanges();
    await vi.advanceTimersByTimeAsync(0);
    expect(sources.mock.calls.length).toBe(first + 1);

    fixture.destroy();
    await vi.advanceTimersByTimeAsync(180_000);
    expect(sources.mock.calls.length).toBe(first + 1);
  });

  it('has no accessibility violations', async () => {
    sources.mockReturnValue(of([source(), source({ service: 'administration', behind: true })]));
    const { element } = await render();

    await expectNoAxeViolations(element);
  });
});
