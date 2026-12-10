import { HttpEventType, provideHttpClient } from '@angular/common/http';
import { HttpTestingController, provideHttpClientTesting } from '@angular/common/http/testing';
import { TestBed } from '@angular/core/testing';
import { BrandingService } from '@erp/core';
import { APPEARANCE_STORAGE, ThemeService } from '@erp/theme';
import { NotificationService, PERMISSION_CHECKER } from '@erp/ui';
import { afterEach, beforeEach, vi } from 'vitest';
import { expectNoAxeViolations } from '../../../../testing/axe';
import { buttonByName, fieldByLabel, headingText, textOf, typeInto } from '../../../../testing/dom';
import { chooseFile, pngFile, textFile } from '../../../../testing/images';
import { MemoryStorage, clearAppearanceFromPage, settle } from '../../../../testing/settings';
import type { MediaAsset } from '../settings-models';
import { SETTINGS_PERMISSIONS } from '../settings-permissions';
import { LoginPageSettingsPage } from './login-page';

const PAGE_URL = '/api/v1/settings/login-page';
const MEDIA_URL = '/api/v1/settings/media';

const LOGO: MediaAsset = { id: 7, purpose: 'login-logo', fileName: 'northwind.png', contentType: 'image/png', size: 5120, width: 256, height: 128, url: '/api/v1/public/media/7' };
const NEW_LOGO: MediaAsset = { id: 9, purpose: 'login-logo', fileName: 'new-logo.png', contentType: 'image/png', size: 2048, width: 128, height: 128, url: '/api/v1/public/media/9' };
const BACKGROUND: MediaAsset = { id: 8, purpose: 'login-background', fileName: 'lagos.png', contentType: 'image/png', size: 900000, width: 2048, height: 1024, url: '/api/v1/public/media/8' };

const HELD = {
  headline: 'Welcome to Northwind',
  message: 'Authorised staff only.',
  accentColor: '#0d9488',
  backgroundColor: '#0f2a22',
  logoAssetId: 7,
  backgroundAssetId: null,
  logo: LOGO,
  background: null,
};

describe('LoginPageSettingsPage', () => {
  const granted = new Set<string>();
  const reload = vi.fn();
  const original = { create: URL.createObjectURL, revoke: URL.revokeObjectURL };

  beforeEach(() => {
    granted.clear();
    granted.add(SETTINGS_PERMISSIONS.loginPage.view);
    granted.add(SETTINGS_PERMISSIONS.loginPage.edit);
    reload.mockClear();
    URL.createObjectURL = vi.fn(() => 'blob:erp-test');
    URL.revokeObjectURL = vi.fn();
    TestBed.configureTestingModule({
      providers: [
        provideHttpClient(),
        provideHttpClientTesting(),
        { provide: APPEARANCE_STORAGE, useValue: new MemoryStorage() },
        { provide: BrandingService, useValue: { reload } },
        { provide: PERMISSION_CHECKER, useValue: { can: (code: string) => granted.has(code) } },
      ],
    });
  });

  afterEach(() => {
    URL.createObjectURL = original.create;
    URL.revokeObjectURL = original.revoke;
    TestBed.inject(HttpTestingController).verify();
    clearAppearanceFromPage();
  });

  const http = () => TestBed.inject(HttpTestingController);
  const toasts = () => TestBed.inject(NotificationService).toasts().map((toast) => toast.message);

  async function render(held: Record<string, unknown> = HELD) {
    const fixture = TestBed.createComponent(LoginPageSettingsPage);
    fixture.detectChanges();
    http().expectOne(PAGE_URL).flush(held);
    await settle();
    fixture.detectChanges();
    await settle();
    const element = fixture.nativeElement as HTMLElement;
    const refresh = async () => {
      fixture.detectChanges();
      await settle();
    };
    const type = async (label: string, value: string) => {
      typeInto(fieldByLabel(element, label), value);
      await refresh();
    };
    return { fixture, element, refresh, type, page: fixture.componentInstance };
  }

  const preview = (element: HTMLElement) => element.querySelector('erp-sign-in-preview') as HTMLElement;
  const screen = (element: HTMLElement) => element.querySelector('erp-sign-in-preview .screen') as HTMLElement;
  const nextSave = () => vi.waitFor(() => http().expectOne({ method: 'PUT', url: PAGE_URL }));
  const upload = () => vi.waitFor(() => http().expectOne({ method: 'POST', url: MEDIA_URL }));

  describe('opening', () => {
    it('shows that it is loading, and then what the sign-in page says and shows, with a preview made of it', async () => {
      const fixture = TestBed.createComponent(LoginPageSettingsPage);
      fixture.detectChanges();
      const element = fixture.nativeElement as HTMLElement;
      expect(element.querySelector('[aria-busy="true"]')).not.toBeNull();

      http().expectOne(PAGE_URL).flush(HELD);
      await settle();
      fixture.detectChanges();
      await settle();

      expect(headingText(element)).toBe('Login page');
      expect(fieldByLabel(element, 'Headline').value).toBe('Welcome to Northwind');
      expect(fieldByLabel(element, 'Message').value).toBe('Authorised staff only.');
      expect(fieldByLabel(element, 'Accent colour').value).toBe('#0d9488');
      expect(fieldByLabel(element, 'Background colour').value).toBe('#0f2a22');
      expect(textOf(element)).toContain('northwind.png');
      expect(textOf(preview(element))).toContain('Welcome to Northwind');
      expect(textOf(preview(element))).toContain('Authorised staff only.');
      expect(textOf(preview(element))).not.toContain('Northwind Traders');
      expect((preview(element).querySelector('.brand .logo img') as HTMLImageElement).getAttribute('src')).toBe('/api/v1/public/media/7');
      expect(textOf(element)).toContain('Everything you see here is saved.');
    });

    it('is the application\'s own page where the organization said nothing, and the preview says Welcome back', async () => {
      const { element } = await render({ headline: null, message: null, accentColor: null, backgroundColor: null, logoAssetId: null, backgroundAssetId: null, logo: null, background: null });

      expect(fieldByLabel(element, 'Headline').value).toBe('');
      expect(textOf(preview(element))).toContain('Welcome back');
      expect(preview(element).querySelector('.brand .mark')).not.toBeNull();
      expect(screen(element).hasAttribute('data-theme')).toBe(false);
    });

    it('says why it could not be loaded, and tries again', async () => {
      const fixture = TestBed.createComponent(LoginPageSettingsPage);
      fixture.detectChanges();
      http().expectOne(PAGE_URL).flush({ status: 503, code: 'service_unavailable', detail: 'The service is unavailable.' }, { status: 503, statusText: 'Unavailable' });
      await settle();
      fixture.detectChanges();
      const element = fixture.nativeElement as HTMLElement;

      expect(textOf(element)).toContain('The login page could not be loaded');
      expect(textOf(element)).toContain('The service is unavailable.');

      buttonByName(element, 'Try again').click();
      http().expectOne(PAGE_URL).flush(HELD);
      await settle();
      fixture.detectChanges();
      await settle();

      expect(fieldByLabel(element, 'Headline').value).toBe('Welcome to Northwind');
    });
  });

  describe('the words and the colours', () => {
    it('are in the preview as they are typed, and are not kept until they are saved', async () => {
      const { element, type } = await render();

      await type('Headline', 'Hello, Lagos');
      await type('Message', 'Line one\nLine two');

      expect(textOf(preview(element))).toContain('Hello, Lagos');
      expect((preview(element).querySelector('.message') as HTMLElement).textContent).toBe('Line one\nLine two');
      expect(textOf(element)).toContain('You have changes that are not saved yet.');
      http().expectNone({ method: 'PUT', url: PAGE_URL });
    });

    it('go back to Welcome back when the headline is emptied', async () => {
      const { element, type } = await render();

      await type('Headline', '   ');

      expect(textOf(preview(element))).toContain('Welcome back');
      expect(textOf(preview(element))).not.toContain('Welcome to Northwind');
    });

    it('are held to the server\'s limits, and say how much is left', async () => {
      const { element, type } = await render();

      await type('Headline', 'x'.repeat(81));
      await type('Message', 'y'.repeat(301));
      buttonByName(element, 'Save').click();
      await settle();

      expect(textOf(element)).toContain('at most 80');
      expect(textOf(element)).toContain('at most 300');
      http().expectNone({ method: 'PUT', url: PAGE_URL });
    });

    it('make the preview a region of the theme made from the accent, and the card opaque over a colour', async () => {
      const { element, type } = await render({ ...HELD, accentColor: null, backgroundColor: null });
      expect(screen(element).hasAttribute('data-theme')).toBe(false);
      expect(screen(element).hasAttribute('data-custom')).toBe(false);

      await type('Accent colour', '#7c3aed');
      await type('Background colour', '#f4efe6');

      expect(screen(element).getAttribute('data-theme')).toBe(TestBed.inject(ThemeService).resolvedTheme());
      expect(screen(element).style.getPropertyValue('--erp-seed-primary-light-fill')).toMatch(/^#[0-9a-f]{6}$/);
      expect(screen(element).style.backgroundColor).toBe('rgb(244, 239, 230)');
      expect(screen(element).hasAttribute('data-custom')).toBe(true);
    });

    it('say, beside the accent, when the colour has to be moved so that the words on buttons can be read, and to what', async () => {
      const { element, type } = await render({ ...HELD, accentColor: null });
      const hint = () => element.querySelector('erp-color-picker .hint')?.textContent;
      await type('Accent colour', '#2563eb');
      expect(hint()).toContain('The colour of the buttons');

      await type('Accent colour', '#fde047');

      expect(hint()).toMatch(/^Shown as #[0-9a-f]{6}: the colour is moved a little/);
    });

    it('can be put back to the built-in colours', async () => {
      const { element, refresh, page } = await render();

      element.querySelector<HTMLButtonElement>('erp-color-picker button[aria-label="Use the built-in colour"]')?.click();
      await refresh();

      expect(page.hasUnsavedChanges()).toBe(true);
      expect(fieldByLabel(element, 'Accent colour').value).toBe('');
    });
  });

  describe('saving', () => {
    it('sends everything the page says, with the ids of the pictures it has, and says it was saved', async () => {
      const { element, type } = await render();
      await type('Headline', '  Hello, Lagos  ');
      await type('Message', 'One\r\nTwo  ');

      buttonByName(element, 'Save').click();
      const request = await nextSave();

      expect(request.request.body).toEqual({ headline: 'Hello, Lagos', message: 'One\nTwo', accentColor: '#0d9488', backgroundColor: '#0f2a22', logoAssetId: 7, backgroundAssetId: null });
      request.flush({ ...HELD, headline: 'Hello, Lagos', message: 'One\nTwo' });
      await vi.waitFor(() => expect(toasts()).toEqual(['The login page was saved.']));

      expect(reload).toHaveBeenCalled();
      expect(textOf(element)).toContain('Everything you see here is saved.');
      expect(buttonByName(element, 'Save').disabled).toBe(true);
    });

    it('has nothing to save when nothing has changed', async () => {
      const { element } = await render();

      expect(buttonByName(element, 'Save').disabled).toBe(true);
      expect(buttonByName(element, 'Discard changes').disabled).toBe(true);
    });

    it('says the words of the server beside what they are about, and keeps the changes', async () => {
      const { element, type } = await render();
      await type('Headline', 'Hello');

      buttonByName(element, 'Save').click();
      (await nextSave()).flush(
        { status: 400, code: 'validation_failed', detail: 'One or more validation errors occurred.', errors: { headline: ['Use one line of at most 80 characters.'] } },
        { status: 400, statusText: 'Bad Request' },
      );
      await vi.waitFor(() => expect(textOf(element)).toContain('Use one line of at most 80 characters.'));

      expect(fieldByLabel(element, 'Headline').value).toBe('Hello');
      expect(toasts()).toEqual([]);
      expect(reload).not.toHaveBeenCalled();
    });

    it('says what no field can take above the form', async () => {
      const { element, type } = await render();
      await type('Headline', 'Hello');

      buttonByName(element, 'Save').click();
      (await nextSave()).flush({ status: 400, code: 'logoAssetId', detail: 'That picture is not on the page any more.', errors: { logoAssetId: ['That picture is not on the page any more.'] } }, { status: 400, statusText: 'Bad Request' });
      await vi.waitFor(() => expect(textOf(element)).toContain('The login page was not saved'));

      expect(textOf(element)).toContain('That picture is not on the page any more.');
    });

    it('goes back to what the server holds when the person discards', async () => {
      const { element, type, refresh } = await render();
      await type('Headline', 'Something else');

      buttonByName(element, 'Discard changes').click();
      await refresh();

      expect(fieldByLabel(element, 'Headline').value).toBe('Welcome to Northwind');
      expect(textOf(preview(element))).toContain('Welcome to Northwind');
      expect(buttonByName(element, 'Save').disabled).toBe(true);
    });
  });

  describe('the pictures', () => {
    it('are shown as they are on the page, to replace or to remove', async () => {
      const { element } = await render();
      const uploads = element.querySelectorAll('erp-image-upload');

      expect(uploads).toHaveLength(2);
      expect(textOf(uploads[0] as HTMLElement)).toContain('northwind.png');
      expect(textOf(uploads[0] as HTMLElement)).toContain('Replace');
      expect(textOf(uploads[1] as HTMLElement)).not.toContain('Replace');
    });

    it('are checked here at once, so that the person is told in a moment, and nothing is sent', async () => {
      const { element, refresh } = await render();

      chooseFile(element, textFile('logo.png'), 0);
      await refresh();
      await vi.waitFor(() => expect(textOf(element)).toContain('is not a PNG, JPEG or WebP'));

      http().expectNone({ method: 'POST', url: MEDIA_URL });
    });

    /** Chooses a file for the logo (0) or the background (1), and waits until the screen has taken it: it reads the file to check it first. */
    async function choose(element: HTMLElement, refresh: () => Promise<void>, name: string, at = 0) {
      chooseFile(element, pngFile(128, 128, name), at);
      await vi.waitFor(() => expect(textOf(element)).toContain(name));
      await refresh();
    }
    const logoShown = (element: HTMLElement) => preview(element).querySelector('.brand .logo img')?.getAttribute('src');
    const created = { status: 201, statusText: 'Created' };

    it('are a change to save as soon as one is chosen: the preview draws it, and nothing is sent yet', async () => {
      const { element, refresh, page } = await render();

      await choose(element, refresh, 'new-logo.png');

      expect(buttonByName(element, 'Save').disabled).toBe(false);
      expect(buttonByName(element, 'Discard changes').disabled).toBe(false);
      expect(page.hasUnsavedChanges()).toBe(true);
      expect(logoShown(element)).toBe('blob:erp-test');
      http().expectNone({ method: 'POST', url: MEDIA_URL });
      expect(reload).not.toHaveBeenCalled();
    });

    it('are sent when the person saves, saying how far it has got, and the page is then saved naming the new one', async () => {
      const { element, refresh } = await render();
      await choose(element, refresh, 'new-logo.png');

      buttonByName(element, 'Save').click();
      const sent = await upload();
      const form = sent.request.body as FormData;
      expect(form.get('purpose')).toBe('login-logo');
      expect((form.get('file') as File).name).toBe('new-logo.png');
      await refresh();
      expect(element.querySelector('erp-image-upload')?.querySelector('erp-spinner')).not.toBeNull();
      http().expectNone({ method: 'PUT', url: PAGE_URL });

      sent.event({ type: HttpEventType.UploadProgress, loaded: 1, total: 2 });
      await refresh();
      expect(textOf(element)).toContain('Sending new-logo.png: 50%');

      sent.flush(NEW_LOGO, created);
      const request = await nextSave();
      expect(request.request.body).toMatchObject({ logoAssetId: 9 });
      request.flush({ ...HELD, logoAssetId: 9, logo: NEW_LOGO });
      await vi.waitFor(() => expect(toasts()).toEqual(['The login page was saved.']));
      await refresh();

      expect(textOf(element)).not.toContain('Sending');
      expect(logoShown(element)).toBe('/api/v1/public/media/9');
      expect(reload).toHaveBeenCalled();
      expect(buttonByName(element, 'Save').disabled).toBe(true);
    });

    it('are both sent, the logo first, before the page is saved', async () => {
      const { element, refresh } = await render();
      await choose(element, refresh, 'new-logo.png');
      await choose(element, refresh, 'lagos.png', 1);

      buttonByName(element, 'Save').click();
      const first = await upload();
      expect((first.request.body as FormData).get('purpose')).toBe('login-logo');
      first.flush(NEW_LOGO, created);
      const second = await upload();
      expect((second.request.body as FormData).get('purpose')).toBe('login-background');
      second.flush(BACKGROUND, created);

      const request = await nextSave();
      expect(request.request.body).toMatchObject({ logoAssetId: 9, backgroundAssetId: 8 });
      request.flush({ ...HELD, logoAssetId: 9, logo: NEW_LOGO, backgroundAssetId: 8, background: BACKGROUND });
      await vi.waitFor(() => expect(toasts()).toEqual(['The login page was saved.']));
    });

    it('can be a background, drawn behind the card before it is sent', async () => {
      const { element, refresh } = await render();

      await choose(element, refresh, 'lagos.png', 1);

      expect(preview(element).querySelector('img.backdrop')?.getAttribute('src')).toBe('blob:erp-test');
      expect(screen(element).hasAttribute('data-custom')).toBe(true);
      expect(buttonByName(element, 'Save').disabled).toBe(false);
    });

    it('are forgotten when the person discards, and never sent', async () => {
      const { element, refresh, page } = await render();
      await choose(element, refresh, 'new-logo.png');

      buttonByName(element, 'Discard changes').click();
      await refresh();

      expect(logoShown(element)).toBe('/api/v1/public/media/7');
      expect(textOf(element)).not.toContain('new-logo.png');
      expect(page.hasUnsavedChanges()).toBe(false);
      expect(URL.revokeObjectURL).toHaveBeenCalledWith('blob:erp-test');
      http().expectNone({ method: 'POST', url: MEDIA_URL });
    });

    it('say why the server did not take one, in its own words, beside it, and nothing after it is sent', async () => {
      const { element, type, refresh, page } = await render();
      await type('Headline', 'Hello');
      await choose(element, refresh, 'new-logo.png');

      buttonByName(element, 'Save').click();
      (await upload()).flush(
        { status: 400, code: 'media.corrupt', detail: 'One or more validation errors occurred.', errors: { file: ['The picture is damaged: its data does not add up.'] } },
        { status: 400, statusText: 'Bad Request' },
      );
      await vi.waitFor(() => expect(textOf(element)).toContain('The picture is damaged: its data does not add up.'));
      await refresh();

      expect(textOf(element)).toContain('The login page was not saved');
      expect(page.hasUnsavedChanges()).toBe(true);
      expect(reload).not.toHaveBeenCalled();
      http().expectNone({ method: 'PUT', url: PAGE_URL });
    });

    it('say that the file is too large when the gateway stopped it, which says no more', async () => {
      const { element, refresh } = await render();
      await choose(element, refresh, 'new-logo.png');

      buttonByName(element, 'Save').click();
      (await upload()).flush('', { status: 413, statusText: 'Payload Too Large' });
      await vi.waitFor(() => expect(textOf(element)).toContain('The file is too large to upload. A logo may be 5 MB.'));
      await refresh();
    });

    it('can be chosen again after one was refused', async () => {
      const { element, refresh } = await render();
      await choose(element, refresh, 'one.png');
      buttonByName(element, 'Save').click();
      (await upload()).flush({ status: 400, code: 'media.unsupported_type', detail: 'No.', errors: { file: ['That kind of picture is not taken.'] } }, { status: 400, statusText: 'Bad Request' });
      await vi.waitFor(() => expect(textOf(element)).toContain('That kind of picture is not taken.'));
      await refresh();

      await choose(element, refresh, 'two.png');
      expect(textOf(element)).not.toContain('That kind of picture is not taken.');
      buttonByName(element, 'Save').click();
      const sent = await upload();
      expect(((sent.request.body as FormData).get('file') as File).name).toBe('two.png');
      sent.flush(NEW_LOGO, created);
      (await nextSave()).flush({ ...HELD, logoAssetId: 9, logo: NEW_LOGO });
      await settle();
    });

    it('are taken off the page when the person removes them, and that is kept when they save, which deletes the picture for good', async () => {
      const { element, refresh, page } = await render();

      [...element.querySelectorAll('erp-image-upload button')].find((button) => button.textContent?.trim() === 'Remove')?.dispatchEvent(new MouseEvent('click', { bubbles: true }));
      await refresh();

      expect(page.hasUnsavedChanges()).toBe(true);
      expect(preview(element).querySelector('.brand .logo img')).toBeNull();
      expect(textOf(element)).toContain('deletes it for good');

      buttonByName(element, 'Save').click();
      const request = await nextSave();
      expect(request.request.body).toMatchObject({ logoAssetId: null });
      request.flush({ ...HELD, logoAssetId: null, logo: null });
      await settle();
    });

    it('come back when the person discards the removal', async () => {
      const { element, refresh } = await render();
      [...element.querySelectorAll('erp-image-upload button')].find((button) => button.textContent?.trim() === 'Remove')?.dispatchEvent(new MouseEvent('click', { bubbles: true }));
      await refresh();

      buttonByName(element, 'Discard changes').click();
      await refresh();

      expect(preview(element).querySelector('.brand .logo img')).not.toBeNull();
      expect(buttonByName(element, 'Save').disabled).toBe(true);
    });
  });

  describe('a person who may only look', () => {
    beforeEach(() => granted.delete(SETTINGS_PERMISSIONS.loginPage.edit));

    it('sees what the page says and shows, as it is, and cannot change or save anything', async () => {
      const { element } = await render();

      expect(textOf(element)).toContain('You can look at the login page. You may not change it.');
      expect(element.querySelector('textarea')).toBeNull();
      expect(textOf(element)).toContain('Welcome to Northwind');
      expect(element.querySelector('input[type="file"]')).toBeNull();
      expect([...element.querySelectorAll('button')].some((button) => button.textContent?.trim() === 'Save')).toBe(false);
    });
  });

  describe('leaving', () => {
    it('is asked about when there are words, colours or pictures that were not saved, and not otherwise', async () => {
      const { type, refresh, element, page } = await render();
      expect(page.hasUnsavedChanges()).toBe(false);

      await type('Headline', 'Changed');
      expect(page.hasUnsavedChanges()).toBe(true);

      buttonByName(element, 'Discard changes').click();
      await refresh();
      expect(page.hasUnsavedChanges()).toBe(false);
    });

    it('is not asked about while it is loading', async () => {
      const fixture = TestBed.createComponent(LoginPageSettingsPage);
      fixture.detectChanges();

      expect(fixture.componentInstance.hasUnsavedChanges()).toBe(false);
      http().expectOne(PAGE_URL).flush(HELD);
      await settle();
    });
  });

  it('has nothing an accessibility check can fault', async () => {
    const { element, type } = await render({ ...HELD, background: BACKGROUND, backgroundAssetId: 8 });
    await expectNoAxeViolations(element);

    await type('Headline', 'x'.repeat(81));
    await expectNoAxeViolations(element);
  });
});
