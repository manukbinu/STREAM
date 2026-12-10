import { httpResource } from '@angular/common/http';
import { DOCUMENT, Service, computed, effect, inject } from '@angular/core';
import { API_PREFIX } from '../http/api-paths';

/**
 * What the sign-in page says and shows, as the organization chose it in Settings, Login Page. Every part may be missing: what is not said is the
 * application's own look. The pictures are addresses on this application's own server (`/api/v1/public/media/{id}`).
 */
export interface LoginPageBranding {
  /** The title of the sign-in card, in place of "Sign in" (one line, at most 80 characters). */
  readonly headline: string | null;
  /** A few words under it, for everybody who is about to sign in (at most 300 characters; lines are kept). */
  readonly message: string | null;
  /** The colour of the page's accents (`#rrggbb`): buttons, links and the mark. It is moved, only as far as needed, so that text on it stays readable. */
  readonly accentColor: string | null;
  /** The colour behind the card (`#rrggbb`), shown where there is no picture, and while it loads. */
  readonly backgroundColor: string | null;
  readonly logoUrl: string | null;
  readonly backgroundUrl: string | null;
}

/** The sign-in page with nothing said: the application's own look. */
export const EMPTY_LOGIN_PAGE: LoginPageBranding = { headline: null, message: null, accentColor: null, backgroundColor: null, logoUrl: null, backgroundUrl: null };

/** `GET /api/v1/public/branding`: what anyone may see before signing in. */
export interface Branding {
  readonly applicationName: string;
  /** The company's own name: the oldest company that is still switched on, or null while there is none. */
  readonly companyName: string | null;
  readonly loginPage: LoginPageBranding;
}

/** What is shown until the server has answered, and when it cannot be reached: the application's own name and look. */
export const DEFAULT_BRANDING: Branding = { applicationName: 'Company ERP', companyName: null, loginPage: EMPTY_LOGIN_PAGE };

/** The tab icon while the organization has not uploaded a logo (`public/favicon.svg`, also named in `index.html`). */
export const DEFAULT_FAVICON = 'favicon.svg';

const COLOUR = /^#[0-9a-f]{6}$/i;

const text = (value: unknown): string | null => (typeof value === 'string' && value.trim() !== '' ? value : null);
const colour = (value: unknown): string | null => (typeof value === 'string' && COLOUR.test(value) ? value.toLowerCase() : null);
/** A picture of this application's own server, and nothing else: the server never says another address, and the page never fetches one. */
const ownAddress = (value: unknown): string | null => (typeof value === 'string' && value.startsWith('/') && !value.startsWith('//') ? value : null);

/** What the server said about the sign-in page, kept only where it is what it should be: a colour is a colour, a picture is on this server. */
export function readLoginPage(value: unknown): LoginPageBranding {
  const page = typeof value === 'object' && value !== null ? (value as Readonly<Record<string, unknown>>) : {};
  return {
    headline: text(page['headline']),
    message: text(page['message']),
    accentColor: colour(page['accentColor']),
    backgroundColor: colour(page['backgroundColor']),
    logoUrl: ownAddress(page['logoUrl']),
    backgroundUrl: ownAddress(page['backgroundUrl']),
  };
}

function readBranding(value: Partial<Record<keyof Branding, unknown>> | null | undefined): Branding {
  const body = value ?? {};
  return {
    applicationName: typeof body.applicationName === 'string' && body.applicationName !== '' ? body.applicationName : DEFAULT_BRANDING.applicationName,
    companyName: text(body.companyName),
    loginPage: readLoginPage(body.loginPage),
  };
}

/**
 * The name, logo, background and words the sign-in page and the browser tab show. Public: it needs no sign-in, so it is read before anyone has
 * signed in. It never blocks anything and never fails visibly: without an answer the default branding is used.
 */
@Service()
export class BrandingService {
  private readonly resource = httpResource<Partial<Record<keyof Branding, unknown>>>(() => `${API_PREFIX}/public/branding`);

  /** What the server said, or the defaults while it has not (yet) said anything. */
  readonly branding = computed<Branding>(() => (this.resource.hasValue() ? readBranding(this.resource.value()) : DEFAULT_BRANDING));
  readonly applicationName = computed(() => this.branding().applicationName);
  /** The name to show people: the company's if it has one, else the application's. */
  readonly displayName = computed(() => this.branding().companyName ?? this.branding().applicationName);
  /** What the sign-in page says and shows. */
  readonly loginPage = computed(() => this.branding().loginPage);
  readonly isLoading = this.resource.isLoading;

  private readonly document = inject(DOCUMENT);

  constructor() {
    effect(() => this.showFavicon(this.loginPage().logoUrl));
  }

  /** Asks the server again what the sign-in page says: the organization has just changed it (Settings, Login Page), and the next person to see it should see that. */
  reload(): void {
    this.resource.reload();
  }

  /** The browser tab's icon: the uploaded logo, or the default one while there is none. */
  private showFavicon(logoUrl: string | null): void {
    let link = this.document.head.querySelector<HTMLLinkElement>('link[rel="icon"]');
    if (link === null) {
      link = this.document.createElement('link');
      link.rel = 'icon';
      this.document.head.append(link);
    }
    // An uploaded logo may be PNG, JPEG or WebP, which its address does not say: the browser reads it from the answer.
    if (logoUrl === null) {
      link.type = 'image/svg+xml';
    } else {
      link.removeAttribute('type');
    }
    link.setAttribute('href', logoUrl ?? DEFAULT_FAVICON);
  }
}
