import { DecimalPipe, LowerCasePipe } from '@angular/common';
import { httpResource } from '@angular/common/http';
import { Component, DestroyRef, computed, inject, isDevMode } from '@angular/core';
import { RouterLink } from '@angular/router';
import { Alert, Card, RefreshButton, Spinner } from '@erp/ui';
import type { SystemStatus } from './system-status.model';

const REFRESH_INTERVAL_MS = 5_000;

/**
 * Foundation page: shows whether the gateway and each service are up, read through the dev proxy.
 * It proves the whole chain (browser, proxy, gateway, services) and is replaced by the login page in Stage 4.
 * Built from the shared library like every other screen: no native controls, no colour of its own.
 */
@Component({
  selector: 'erp-system-status',
  imports: [DecimalPipe, LowerCasePipe, RouterLink, Alert, Card, RefreshButton, Spinner],
  templateUrl: './system-status.html',
  styleUrl: './system-status.scss',
})
export class SystemStatusPage {
  protected readonly status = httpResource<SystemStatus>(() => '/api/v1/system/status');

  /** The UI kit exists only in development builds, so only they link to it. */
  protected readonly showDevLinks = isDevMode();

  /** The last good report, or undefined. Reading `value()` of a resource in its error state throws, so it is always guarded. */
  protected readonly report = computed(() => (this.status.hasValue() ? this.status.value() : undefined));

  constructor() {
    // Polling also lets the page recover by itself once a stopped platform is started.
    const timer = setInterval(() => this.status.reload(), REFRESH_INTERVAL_MS);
    inject(DestroyRef).onDestroy(() => clearInterval(timer));
  }
}
