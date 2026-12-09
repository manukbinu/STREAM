import { httpResource } from '@angular/common/http';
import { Service, computed } from '@angular/core';
import { API_PREFIX } from '../http/api-paths';

/** `GET /api/v1/public/branding`: what anyone may see before signing in. */
export interface Branding {
  readonly applicationName: string;
  /** The company's own name, once there is a company to name (Stage 5). */
  readonly companyName: string | null;
  readonly logoUrl: string | null;
  readonly backgroundUrl: string | null;
}

/** What is shown until the server has answered, and when it cannot be reached: the application's own name and no pictures. */
export const DEFAULT_BRANDING: Branding = { applicationName: 'Company ERP', companyName: null, logoUrl: null, backgroundUrl: null };

/**
 * The name, logo and background the sign-in page and the browser tab show. Public: it needs no sign-in, so it is read before anyone has
 * signed in. It never blocks anything and never fails visibly: without an answer the default branding is used.
 */
@Service()
export class BrandingService {
  private readonly resource = httpResource<Branding>(() => `${API_PREFIX}/public/branding`);

  /** What the server said, or the defaults while it has not (yet) said anything. */
  readonly branding = computed<Branding>(() => (this.resource.hasValue() ? { ...DEFAULT_BRANDING, ...this.resource.value() } : DEFAULT_BRANDING));
  readonly applicationName = computed(() => this.branding().applicationName);
  /** The name to show people: the company's if it has one, else the application's. */
  readonly displayName = computed(() => this.branding().companyName ?? this.branding().applicationName);
  readonly isLoading = this.resource.isLoading;
}
