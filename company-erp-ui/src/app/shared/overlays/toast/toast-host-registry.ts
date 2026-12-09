import { Service, signal } from '@angular/core';

/**
 * Knows which `erp-toast-host` is the one that draws. The application's root template has one; the UI kit page has another of its own.
 * Both drawing every toast would show each twice, announce it twice and stack the same buttons on top of each other, so only the
 * first one that exists draws. When it goes, the next takes over.
 */
@Service()
export class ToastHostRegistry {
  private readonly hosts = signal<readonly symbol[]>([]);

  register(host: symbol): void {
    this.hosts.update((current) => [...current, host]);
  }

  unregister(host: symbol): void {
    this.hosts.update((current) => current.filter((candidate) => candidate !== host));
  }

  /** Whether `host` is the one that draws. */
  isPrimary(host: symbol): boolean {
    return this.hosts()[0] === host;
  }
}
