import { DecimalPipe, LowerCasePipe } from '@angular/common';
import { httpResource } from '@angular/common/http';
import { Component, DestroyRef, computed, inject } from '@angular/core';
import type { SystemStatus } from './system-status.model';

const REFRESH_INTERVAL_MS = 5_000;

/**
 * Stage 1 foundation page: shows whether the gateway and each service are up, read through the dev proxy.
 * It proves the whole chain (browser, proxy, gateway, services) and is replaced by the login page in Stage 4.
 */
@Component({
  selector: 'erp-system-status',
  imports: [DecimalPipe, LowerCasePipe],
  templateUrl: './system-status.html',
  styleUrl: './system-status.scss',
})
export class SystemStatusPage {
  protected readonly status = httpResource<SystemStatus>(() => '/api/v1/system/status');

  /** The last good report, or undefined. Reading `value()` of a resource in its error state throws, so it is always guarded. */
  protected readonly report = computed(() => (this.status.hasValue() ? this.status.value() : undefined));

  constructor() {
    // Polling also lets the page recover by itself once a stopped platform is started.
    const timer = setInterval(() => this.status.reload(), REFRESH_INTERVAL_MS);
    inject(DestroyRef).onDestroy(() => clearInterval(timer));
  }
}
