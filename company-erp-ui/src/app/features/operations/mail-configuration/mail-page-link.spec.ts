import { Component, signal } from '@angular/core';
import { TestBed } from '@angular/core/testing';
import { Router } from '@angular/router';
import { ConfirmService, ModalRef, PERMISSION_CHECKER } from '@erp/ui';
import { beforeEach, vi } from 'vitest';
import { expectNoAxeViolations } from '../../../../testing/axe';
import { OPERATIONS_PERMISSIONS } from '../permissions';
import { MAIL_CONFIGURATION_ROUTE, MailPageLink } from './mail-page-link';

@Component({ imports: [MailPageLink], template: '<a class="note" erpMailPage>Set up your mail</a>' })
class Host {}

describe('MailPageLink', () => {
  const navigateByUrl = vi.fn<(url: string) => Promise<boolean>>(() => Promise.resolve(true));
  const ask = vi.fn<ConfirmService['ask']>();
  let allowed: (code: string) => boolean;
  const dirty = signal(false);

  beforeEach(() => {
    allowed = () => true;
    dirty.set(false);
    navigateByUrl.mockClear();
    ask.mockReset().mockResolvedValue(true);
  });

  function render(inAWindow = true) {
    TestBed.configureTestingModule({
      providers: [
        { provide: Router, useValue: { navigateByUrl } },
        { provide: ConfirmService, useValue: { ask } },
        { provide: PERMISSION_CHECKER, useValue: { can: (code: string) => allowed(code) } },
        ...(inAWindow ? [{ provide: ModalRef, useValue: { dirty: dirty.asReadonly() } }] : []),
      ],
    });
    const fixture = TestBed.createComponent(Host);
    document.body.append(fixture.nativeElement);
    fixture.detectChanges();
    const element = fixture.nativeElement as HTMLElement;
    const link = element.querySelector('a') as HTMLAnchorElement;

    /** Clicks as a person does, and says whether the browser was left to follow the link itself (the screen's handler did not take the click). */
    const click = async (init: MouseEventInit = {}): Promise<{ readonly leftToTheBrowser: boolean }> => {
      let leftToTheBrowser = false;
      // A listener above the link sees whether the link's own handler took the click, and keeps jsdom from trying to follow a link.
      element.addEventListener('click', (event) => {
        leftToTheBrowser = !event.defaultPrevented;
        event.preventDefault();
      });
      link.dispatchEvent(new MouseEvent('click', { bubbles: true, cancelable: true, button: 0, ...init }));
      // The link goes on asynchronously (it may ask first): let it.
      await new Promise<void>((resolve) => setTimeout(resolve));
      return { leftToTheBrowser };
    };
    return { fixture, element, link, click };
  }

  it('goes to Operations, Settings, Mail Configuration for a person who may see that page', () => {
    const { link } = render();

    expect(link.getAttribute('href')).toBe(MAIL_CONFIGURATION_ROUTE);
    expect(MAIL_CONFIGURATION_ROUTE).toBe('/operations/mail-configuration');
  });

  it('goes to Settings, Mail, which everybody has, for a person who may not', () => {
    allowed = (code) => code !== OPERATIONS_PERMISSIONS.mailConfiguration.view;
    const { link } = render();

    expect(link.getAttribute('href')).toBe('/settings/mail');
  });

  it('takes the click itself and goes there by the router, so that the page opens in front of the list', async () => {
    const { click } = render();

    const { leftToTheBrowser } = await click();

    expect(leftToTheBrowser).toBe(false);
    expect(navigateByUrl).toHaveBeenCalledExactlyOnceWith('/operations/mail-configuration');
    expect(ask).not.toHaveBeenCalled();
  });

  it.each([
    ['a click with the control key', { ctrlKey: true }],
    ['a click with the command key', { metaKey: true }],
    ['a click with the shift key', { shiftKey: true }],
    ['a click with the alt key', { altKey: true }],
    ['a click of the middle button', { button: 1 }],
  ] as const)('leaves %s to the browser, which opens the link in a new tab or window as it does for any link', async (_name, init) => {
    const { click } = render();

    const { leftToTheBrowser } = await click(init);

    expect(leftToTheBrowser).toBe(true);
    expect(navigateByUrl).not.toHaveBeenCalled();
  });

  it('asks first when the window it is in has changes that were not saved, and goes on when the person says they may be lost', async () => {
    dirty.set(true);
    const { click } = render();

    await click();

    expect(ask).toHaveBeenCalledWith(expect.objectContaining({ title: 'Discard changes?', confirmLabel: 'Discard', cancelLabel: 'Keep editing', tone: 'danger' }));
    expect(navigateByUrl).toHaveBeenCalledExactlyOnceWith('/operations/mail-configuration');
  });

  it('stays where the person is when they would rather keep editing', async () => {
    dirty.set(true);
    ask.mockResolvedValue(false);
    const { click } = render();

    await click();

    expect(ask).toHaveBeenCalledOnce();
    expect(navigateByUrl).not.toHaveBeenCalled();
  });

  it('asks nothing when the window has nothing unsaved, nor when the link is not in a window', async () => {
    const inAWindow = render(true);
    await inAWindow.click();
    TestBed.resetTestingModule();
    navigateByUrl.mockClear();

    const onAPage = render(false);
    await onAPage.click();

    expect(ask).not.toHaveBeenCalled();
    expect(navigateByUrl).toHaveBeenCalledOnce();
  });

  it('has no accessibility violations', async () => {
    const { element } = render();

    await expectNoAxeViolations(element);
  });
});
