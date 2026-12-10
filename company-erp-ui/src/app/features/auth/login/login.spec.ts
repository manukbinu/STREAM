import { provideHttpClient } from '@angular/common/http';
import { HttpTestingController, provideHttpClientTesting } from '@angular/common/http/testing';
import { Component } from '@angular/core';
import { TestBed } from '@angular/core/testing';
import { Router, provideRouter } from '@angular/router';
import { RouterTestingHarness } from '@angular/router/testing';
import { AUTH_CHANNEL, AuthService } from '@erp/core';
import { APPEARANCE_STORAGE, SIGN_IN_BRAND, ThemeService, type AppearanceStorage } from '@erp/theme';
import { afterEach, beforeEach, vi } from 'vitest';
import { expectNoAxeViolations } from '../../../../testing/axe';
import { problem, sessionResponse, silentChannel } from '../../../../testing/core';
import { buttonByName, fieldByLabel, headingText, textOf, typeInto } from '../../../../testing/dom';
import { LoginPage } from './login';

@Component({ template: 'home' })
class Landing {}

class MemoryStorage implements AppearanceStorage {
  value: string | null = null;
  read = () => this.value;
  write = (value: string) => {
    this.value = value;
  };
  clear = () => {
    this.value = null;
  };
}

describe('LoginPage', () => {
  beforeEach(() => {
    localStorage.clear();
    TestBed.configureTestingModule({
      providers: [
        provideHttpClient(),
        provideHttpClientTesting(),
        provideRouter([
          { path: 'login', component: LoginPage },
          { path: 'settings/theme', component: Landing },
          { path: '', component: Landing },
        ]),
        { provide: AUTH_CHANNEL, useValue: silentChannel() },
        { provide: APPEARANCE_STORAGE, useValue: new MemoryStorage() },
      ],
    });
  });

  afterEach(() => {
    const http = TestBed.inject(HttpTestingController);
    http.match('/api/v1/public/branding');
    http.verify();
    document.documentElement.removeAttribute('data-theme');
  });

  async function open(url = '/login') {
    const harness = await RouterTestingHarness.create();
    await harness.navigateByUrl(url, LoginPage);
    harness.detectChanges();
    const http = TestBed.inject(HttpTestingController);
    return { harness, element: harness.routeNativeElement as HTMLElement, http, auth: TestBed.inject(AuthService), router: TestBed.inject(Router) };
  }

  async function fillAndSubmit(element: HTMLElement, harness: RouterTestingHarness, password = 'a long password') {
    typeInto(fieldByLabel(element, 'Username or email'), 'ada');
    typeInto(fieldByLabel(element, 'Password'), password);
    harness.detectChanges();
    buttonByName(element, 'Sign in').click();
    harness.detectChanges();
  }

  it('asks for a username or email and a password, and offers to remember the person', async () => {
    const { element } = await open();

    expect(headingText(element)).toBe('Welcome back');
    expect(textOf(element)).toContain('Sign in with your work email or username.');
    expect(fieldByLabel(element, 'Username or email').getAttribute('autocomplete')).toBe('username');
    expect(fieldByLabel(element, 'Password').getAttribute('autocomplete')).toBe('current-password');
    expect(fieldByLabel(element, 'Remember me').type).toBe('checkbox');
    expect(buttonByName(element, 'Sign in')).toBeTruthy();
  });

  it('puts the cursor in the first field', async () => {
    const { element } = await open();
    await vi.waitFor(() => expect(document.activeElement).toBe(fieldByLabel(element, 'Username or email')));
  });

  it('says what is missing, and signs nobody in, when the form is sent empty', async () => {
    const { harness, element, http } = await open();

    buttonByName(element, 'Sign in').click();
    harness.detectChanges();

    expect(textOf(element)).toContain('Username or email is required');
    expect(textOf(element)).toContain('Password is required');
    http.expectNone('/api/v1/auth/login');
  });

  it('signs in with what was typed, and goes to the page the person was heading for', async () => {
    const { harness, element, http, auth, router } = await open('/login?returnUrl=%2Fsettings%2Ftheme');
    fieldByLabel(element, 'Remember me').click();

    await fillAndSubmit(element, harness);
    const request = http.expectOne('/api/v1/auth/login');
    expect(request.request.body).toEqual({ usernameOrEmail: 'ada', password: 'a long password', rememberMe: true });
    request.flush(sessionResponse());

    await vi.waitFor(() => expect(router.url).toBe('/settings/theme'));
    expect(auth.isAuthenticated()).toBe(true);
  });

  it('goes home when there was no page in mind, and ignores a return address that leaves the site', async () => {
    const { harness, element, http, router } = await open('/login?returnUrl=%2F%2Fevil.example');

    await fillAndSubmit(element, harness);
    http.expectOne('/api/v1/auth/login').flush(sessionResponse());

    await vi.waitFor(() => expect(router.url).toBe('/'));
  });

  it('tells the person the sign-in did not work, keeps what they typed as a username, and empties the password', async () => {
    const { harness, element, http, router } = await open();

    await fillAndSubmit(element, harness, 'wrong password');
    http.expectOne('/api/v1/auth/login').flush(problem(401, 'auth.invalid_credentials', 'The username or password is incorrect.'), { status: 401, statusText: 'Unauthorized' });
    await vi.waitFor(() => expect(textOf(element)).toContain('The username or password is incorrect.'));
    harness.detectChanges();

    expect(fieldByLabel(element, 'Username or email').value).toBe('ada');
    expect(fieldByLabel(element, 'Password').value).toBe('');
    expect(document.activeElement).toBe(fieldByLabel(element, 'Password'));
    expect(router.url).toBe('/login');
    expect(element.querySelector('[role="alert"]')).not.toBeNull();
  });

  it('says how long to wait when there have been too many attempts', async () => {
    const { harness, element, http } = await open();

    await fillAndSubmit(element, harness);
    http.expectOne('/api/v1/auth/login').flush(problem(429, 'rate_limited', 'Too many attempts.'), { status: 429, statusText: 'Too Many Requests', headers: { 'Retry-After': '30' } });

    await vi.waitFor(() => expect(textOf(element)).toContain('Try again in 30 seconds'));
  });

  it('says so, with a reference to quote, when the server is the one that failed', async () => {
    const { harness, element, http } = await open();

    await fillAndSubmit(element, harness);
    http.expectOne('/api/v1/auth/login').flush(problem(503, 'service_unavailable', 'The service is unavailable.', { correlationId: 'abc123' }), { status: 503, statusText: 'Unavailable' });

    await vi.waitFor(() => expect(textOf(element)).toContain('Reference: abc123'));
  });

  it('shows why the person is here when their session ended, and lets them dismiss it', async () => {
    const { harness, element, http, auth } = await open();
    const started = auth.signIn({ usernameOrEmail: 'ada', password: 'x', rememberMe: false });
    http.expectOne('/api/v1/auth/login').flush(sessionResponse());
    await started;
    const signingOut = auth.signOut();
    http.expectOne('/api/v1/auth/logout').flush(null, { status: 204, statusText: 'No Content' });
    await signingOut;
    expect(auth.notice()?.message).toBe('You have been signed out.');
    harness.detectChanges();

    expect(textOf(element)).toContain('You have been signed out.');

    buttonByName(element, 'Dismiss').click();
    harness.detectChanges();

    expect(textOf(element)).not.toContain('You have been signed out.');
  });

  it('switches the theme from the corner of the page, without signing in', async () => {
    const { harness, element } = await open();
    const theme = TestBed.inject(ThemeService);

    buttonByName(element, 'Dark').click();
    harness.detectChanges();

    expect(theme.mode()).toBe('dark');
  });

  it('shows the product beside the form: what it does, a slide for each part, and where it is made for', async () => {
    const { element } = await open();
    const product = element.querySelector('erp-visual-panel aside') as HTMLElement;

    expect(product.getAttribute('aria-label')).toBe('About Quadfarm ERP');
    expect(product.querySelector('h2')?.textContent).toBe('One system for buying, people and money.');
    expect(textOf(product)).toContain('QuadFarm Digital Solutions');
    expect([...product.querySelectorAll('erp-carousel .slide')].map((slide) => slide.getAttribute('aria-label'))).toEqual([
      '1 of 3: Procurement',
      '2 of 3: HR',
      '3 of 3: Finance',
    ]);
    expect(textOf(product)).toContain('United Arab Emirates');
    expect(textOf(product)).toContain('India');
    expect(product.querySelector('img')?.getAttribute('src')).toBe('brand/quadfarm-icon.svg');
  });

  it('links to the company website, in a new tab, once its address is set, and shows no link without one', async () => {
    const brand = SIGN_IN_BRAND as { website: string | null };
    const configured = brand.website;
    try {
      brand.website = null;
      const without = await open();
      expect(without.element.querySelector('erp-visual-panel a')).toBeNull();

      brand.website = 'https://www.example.com/';
      const fixture = TestBed.createComponent(LoginPage);
      fixture.detectChanges();
      const element = fixture.nativeElement as HTMLElement;
      const links = [...element.querySelectorAll<HTMLAnchorElement>('erp-visual-panel a')];

      expect(links.map((link) => link.textContent?.trim())).toEqual(['QuadFarm Digital Solutions', 'Visit our website']);
      for (const link of links) {
        expect(link.getAttribute('href')).toBe('https://www.example.com/');
        expect(link.getAttribute('target')).toBe('_blank');
        expect(link.getAttribute('rel')).toBe('noopener noreferrer');
        expect(link.getAttribute('aria-label')).toContain('opens in a new tab');
      }
      await expectNoAxeViolations(element);
    } finally {
      brand.website = configured;
    }
  });

  it('says that an administrator resets a forgotten password, when asked, without signing anybody in', async () => {
    const { harness, element, http } = await open();
    const forgot = buttonByName(element, 'Forgot password?');
    expect(forgot.getAttribute('aria-expanded')).toBe('false');

    forgot.click();
    harness.detectChanges();

    await vi.waitFor(() => expect(textOf(document.body)).toContain('Your administrator can reset it.'));
    expect(forgot.getAttribute('aria-expanded')).toBe('true');
    http.expectNone('/api/v1/auth/login');
    forgot.click();
    harness.detectChanges();
  });

  it('names the product and no company, since there may be more than one', async () => {
    const { harness, element, http } = await open();
    http.expectOne('/api/v1/public/branding').flush({ applicationName: 'Company ERP', companyName: 'Northwind Traders', loginPage: { headline: 'Hello' } });

    await vi.waitFor(() => {
      harness.detectChanges();
      expect(headingText(element)).toBe('Hello');
    });
    expect(textOf(element)).toContain('Quadfarm ERP');
    expect(textOf(element)).not.toContain('Northwind Traders');
  });

  describe('what the organization chose for the page', () => {
    const CHOSEN = {
      applicationName: 'Company ERP',
      companyName: 'Northwind Traders',
      loginPage: {
        headline: 'Welcome to Northwind',
        message: 'Authorised staff only.\nAsk IT if you cannot sign in.',
        accentColor: '#0d9488',
        backgroundColor: '#0f2a22',
        logoUrl: '/api/v1/public/media/7',
        backgroundUrl: '/api/v1/public/media/8',
      },
    };

    const frame = (element: HTMLElement) => element.querySelector('erp-auth-frame main') as HTMLElement;

    async function openBranded(branding: Record<string, unknown> = CHOSEN) {
      const opened = await open();
      opened.http.expectOne('/api/v1/public/branding').flush(branding);
      await vi.waitFor(() => {
        opened.harness.detectChanges();
        expect(headingText(opened.element)).toBe((branding['loginPage'] as { headline?: string }).headline ?? 'Welcome back');
        expect(opened.element.querySelector('erp-auth-frame main')?.getAttribute('data-custom') !== null).toBe(
          Boolean((branding['loginPage'] as { backgroundColor?: string }).backgroundColor),
        );
      });
      return opened;
    }

    it('says the headline in place of "Welcome back", and the message under it with its lines, and still says what to type', async () => {
      const { element } = await openBranded();

      expect(headingText(element)).toBe('Welcome to Northwind');
      expect(textOf(element)).toContain('Sign in with your work email or username.');
      const message = element.querySelector('p.message') as HTMLElement;
      expect(message.textContent).toBe('Authorised staff only.\nAsk IT if you cannot sign in.');
      expect(buttonByName(element, 'Sign in')).toBeTruthy();
    });

    it('says "Welcome back" when the organization said nothing', async () => {
      const { element } = await openBranded({ applicationName: 'Company ERP', companyName: 'Northwind Traders', loginPage: {} });

      expect(headingText(element)).toBe('Welcome back');
      expect(element.querySelector('p.message')).toBeNull();
    });

    it('shows the logo, in a slot of its own that is the room kept for it, in place of the mark', async () => {
      const { element } = await openBranded();
      const logo = element.querySelector('.brand .logo img') as HTMLImageElement;

      expect(logo.getAttribute('src')).toBe('/api/v1/public/media/7');
      expect(logo.getAttribute('alt')).toBe('');
      // The picture fills its slot (it is not told a size that its shape may not have), is the first thing fetched, and may be as wide as the form.
      expect(logo.hasAttribute('width')).toBe(false);
      expect(logo.getAttribute('fetchpriority')).toBe('high');
      expect(logo.getAttribute('sizes')).toBe('25rem');
      expect(element.querySelector('.brand .mark')).toBeNull();
    });

    it('shows the background picture behind the form, fetched first, in the room of the sign-in panel, with a dimming layer and no words of its own', async () => {
      const { element } = await openBranded();
      const picture = element.querySelector('img.backdrop') as HTMLImageElement;

      expect(picture.getAttribute('src')).toBe('/api/v1/public/media/8');
      expect(picture.getAttribute('fetchpriority')).toBe('high');
      expect(picture.getAttribute('sizes')).toBe('(min-width: 75rem) 34vw, 66vw');
      expect(frame(element).contains(picture)).toBe(true);
      expect(picture.getAttribute('alt')).toBe('');
      expect(frame(element).querySelector('.scrim')).not.toBeNull();
      expect(frame(element).hasAttribute('data-custom')).toBe(true);
    });

    it('shows the background colour behind the card, which shows until a picture has arrived', async () => {
      const { element } = await openBranded({ ...CHOSEN, loginPage: { ...CHOSEN.loginPage, backgroundUrl: null } });

      expect(frame(element).style.backgroundColor).toBe('rgb(15, 42, 34)');
      expect(element.querySelector('img.backdrop')).toBeNull();
      expect(frame(element).hasAttribute('data-custom')).toBe(true);
    });

    it('is a region of the theme in force, made from the accent, and only then', async () => {
      const { element } = await openBranded();
      const main = frame(element);

      expect(['light', 'dark']).toContain(main.getAttribute('data-theme'));
      expect(main.getAttribute('data-theme')).toBe(TestBed.inject(ThemeService).resolvedTheme());
      expect(main.style.getPropertyValue('--erp-seed-primary-light-fill')).toMatch(/^#[0-9a-f]{6}$/);
      expect(main.style.getPropertyValue('--erp-seed-primary-dark-fill')).toMatch(/^#[0-9a-f]{6}$/);
      expect(document.documentElement.style.getPropertyValue('--erp-seed-primary-light-fill')).toBe('');
    });

    it('follows the theme the visitor chooses', async () => {
      const { harness, element } = await openBranded();

      buttonByName(element, 'Dark').click();
      harness.detectChanges();

      expect(frame(element).getAttribute('data-theme')).toBe('dark');
    });

    it('is the application\'s own page when the organization chose no colour or picture', async () => {
      const { element } = await openBranded({ applicationName: 'Company ERP', companyName: 'Northwind Traders', loginPage: { headline: 'Hello' } });
      const main = frame(element);

      expect(main.hasAttribute('data-theme')).toBe(false);
      expect(main.hasAttribute('data-custom')).toBe(false);
      expect(main.getAttribute('style') ?? '').toBe('');
      expect(element.querySelector('img.backdrop')).toBeNull();
    });

    it('does not fetch a picture from anywhere but this server', async () => {
      const { element } = await openBranded({
        ...CHOSEN,
        loginPage: { ...CHOSEN.loginPage, logoUrl: 'https://elsewhere.example/logo.png', backgroundUrl: '//elsewhere.example/b.png' },
      });

      expect(element.querySelector('.brand .logo')).toBeNull();
      expect(element.querySelector('img.backdrop')).toBeNull();
      expect([...element.querySelectorAll('img')].map((image) => image.getAttribute('src'))).toEqual(
        expect.not.arrayContaining([expect.stringContaining('elsewhere')]),
      );
    });

    it('neither shows nor fetches its picture on a phone, where the form has the whole screen', async () => {
      Object.defineProperty(window, 'matchMedia', {
        configurable: true,
        value: (query: string) => ({ matches: query !== '(min-width: 48rem)', addEventListener: () => undefined, removeEventListener: () => undefined }),
      });
      try {
        const { element } = await openBranded();

        expect(element.querySelector('img.backdrop')).toBeNull();
        // The colour is still behind the form, so the form is still on a card of its own.
        expect(frame(element).style.backgroundColor).toBe('rgb(15, 42, 34)');
        expect(frame(element).hasAttribute('data-custom')).toBe(true);
      } finally {
        Reflect.deleteProperty(window, 'matchMedia');
      }
    });

    it('changes only the sign-in panel: the product panel says the same whatever the organization chose', async () => {
      const { element } = await openBranded();
      const product = element.querySelector('erp-visual-panel') as HTMLElement;

      expect(textOf(product)).toContain('One system for buying, people and money.');
      expect(textOf(product)).not.toContain('Northwind');
      expect(product.querySelector('[style*="--erp-seed"]')).toBeNull();
      expect(frame(element).contains(product)).toBe(false);
    });

    it('has nothing an accessibility check can fault with a colour and a picture behind the card, in both themes', async () => {
      const { harness, element } = await openBranded();
      await expectNoAxeViolations(element);

      buttonByName(element, 'Dark').click();
      harness.detectChanges();
      await expectNoAxeViolations(element);

      buttonByName(element, 'Sign in').click();
      harness.detectChanges();
      await expectNoAxeViolations(element);
    });
  });

  it('has nothing an accessibility check can fault, empty, with errors showing, and after a failed sign-in', async () => {
    const { harness, element, http } = await open();
    await expectNoAxeViolations(element);

    buttonByName(element, 'Sign in').click();
    harness.detectChanges();
    await expectNoAxeViolations(element);

    await fillAndSubmit(element, harness);
    http.expectOne('/api/v1/auth/login').flush(problem(401, 'auth.invalid_credentials', 'The username or password is incorrect.'), { status: 401, statusText: 'Unauthorized' });
    await vi.waitFor(() => expect(textOf(element)).toContain('incorrect'));
    harness.detectChanges();
    await expectNoAxeViolations(element);
  });
});
