import { provideHttpClient } from '@angular/common/http';
import { HttpTestingController, provideHttpClientTesting } from '@angular/common/http/testing';
import { TestBed } from '@angular/core/testing';
import { provideRouter } from '@angular/router';
import { afterEach, vi } from 'vitest';
import { SystemStatusPage } from './system-status';
import type { SystemStatus } from './system-status.model';

const STATUS_URL = '/api/v1/system/status';

const report: SystemStatus = {
  status: 'Unhealthy',
  services: [
    { name: 'gateway', status: 'Healthy', durationMs: 0.4 },
    { name: 'identity', status: 'Healthy', durationMs: 12.2 },
    { name: 'administration', status: 'Unhealthy', durationMs: 3001 },
    { name: 'audit', status: 'Healthy', durationMs: 8 },
  ],
};

describe('SystemStatusPage', () => {
  afterEach(() => vi.useRealTimers());

  function render() {
    TestBed.configureTestingModule({ providers: [provideHttpClient(), provideHttpClientTesting(), provideRouter([])] });

    const fixture = TestBed.createComponent(SystemStatusPage);
    // First change detection starts the resource's request. Do not await stability here: Angular counts an in-flight
    // HTTP request as pending work, so whenStable() would wait for a response the test has not flushed yet.
    fixture.detectChanges();

    return {
      fixture,
      http: TestBed.inject(HttpTestingController),
      element: fixture.nativeElement as HTMLElement,
    };
  }

  it('asks the gateway for the platform status', () => {
    const { http, element } = render();

    expect(element.textContent).toContain('Checking the platform');
    http.expectOne(STATUS_URL).flush(report);
    http.verify();
  });

  it('shows every service with its state', async () => {
    const { fixture, http, element } = render();

    http.expectOne(STATUS_URL).flush(report);
    await fixture.whenStable();

    const items = element.querySelectorAll('.status__item');
    expect(items).toHaveLength(4);
    expect(items[2].textContent).toContain('administration');
    expect(items[2].getAttribute('data-state')).toBe('unhealthy');
    expect(items[0].getAttribute('data-state')).toBe('healthy');
    expect(element.querySelector('.status__overall')?.textContent).toContain('Unhealthy');
  });

  it('tells the user when the gateway cannot be reached', async () => {
    const { fixture, http, element } = render();

    http.expectOne(STATUS_URL).flush('unreachable', { status: 502, statusText: 'Bad Gateway' });
    await fixture.whenStable();

    expect(element.querySelector('[role="alert"]')?.textContent).toContain('gateway cannot be reached');
    expect(element.querySelectorAll('.status__item')).toHaveLength(0);
  });

  it('recovers by itself once the platform comes up', async () => {
    // Only the polling timer is faked: whenStable() still needs the real ones.
    vi.useFakeTimers({ toFake: ['setInterval', 'clearInterval'] });
    const { fixture, http, element } = render();

    http.expectOne(STATUS_URL).flush('down', { status: 502, statusText: 'Bad Gateway' });
    await fixture.whenStable();
    expect(element.querySelector('[role="alert"]')).not.toBeNull();

    vi.advanceTimersByTime(5_000);
    fixture.detectChanges(); // the reload is issued by the resource's effect
    http.expectOne(STATUS_URL).flush(report);
    await fixture.whenStable();

    expect(element.querySelector('[role="alert"]')).toBeNull();
    expect(element.querySelectorAll('.status__item')).toHaveLength(4);
  });
});
