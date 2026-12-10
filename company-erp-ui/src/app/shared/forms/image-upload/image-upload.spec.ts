import { Component, signal } from '@angular/core';
import { TestBed } from '@angular/core/testing';
import { FormControl, ReactiveFormsModule, Validators } from '@angular/forms';
import { afterEach, beforeEach, vi } from 'vitest';
import { expectNoAxeViolations } from '../../../../testing/axe';
import { ModalRef } from '../../modal/modal-ref';
import { ImageUpload } from './image-upload';
import { GIF, SVG, TEXT, fileOf, jpegBytes, pngBytes, webpBytes } from './image-samples';

@Component({
  imports: [ReactiveFormsModule, ImageUpload],
  template: `
    <erp-image-upload
      label="Logo"
      [maxBytes]="maxBytes()"
      [maxWidth]="maxWidth()"
      [maxHeight]="maxHeight()"
      [busy]="busy()"
      [error]="error()"
      [currentUrl]="currentUrl()"
      [currentName]="currentName()"
      [readonly]="readonly()"
      [hint]="hint()"
      (removed)="removedCount.set(removedCount() + 1)"
      [formControl]="control"
    />
  `,
})
class Host {
  readonly control = new FormControl<File | null>(null);
  readonly maxBytes = signal(1_048_576);
  readonly maxWidth = signal<number | null>(1024);
  readonly maxHeight = signal<number | null>(1024);
  readonly busy = signal(false);
  readonly error = signal<string | null>(null);
  readonly currentUrl = signal<string | null>(null);
  readonly currentName = signal<string | null>(null);
  readonly readonly = signal(false);
  readonly hint = signal<string | undefined>(undefined);
  readonly removedCount = signal(0);
}

@Component({ imports: [ImageUpload], template: `<erp-image-upload ariaLabel="Background" [(value)]="file" />` })
class PlainHost {
  readonly file = signal<File | null>(null);
}

/** What the browser hands over when files are dragged: a list of types, and the files once they are dropped. */
function drag(type: string, files: File[] = [], types = ['Files'], relatedTarget: Element | null = null): Event {
  const event = new Event(type, { bubbles: true, cancelable: true });
  Object.defineProperty(event, 'dataTransfer', { value: { types, files, dropEffect: 'none' } });
  Object.defineProperty(event, 'relatedTarget', { value: relatedTarget });
  return event;
}

describe('ImageUpload', () => {
  // The page makes an address for a file with `URL.createObjectURL`, which the test environment has, for its own kind of file and not for jsdom's.
  const original = { create: URL.createObjectURL, revoke: URL.revokeObjectURL };
  let urls = 0;
  let revoked: string[];

  beforeEach(() => {
    revoked = [];
    urls = 0;
    URL.createObjectURL = vi.fn(() => `blob:erp-test-${++urls}`);
    URL.revokeObjectURL = vi.fn((url: string) => {
      revoked.push(url);
    });
  });

  afterEach(() => {
    URL.createObjectURL = original.create;
    URL.revokeObjectURL = original.revoke;
    TestBed.resetTestingModule();
  });

  async function settle(fixture: { detectChanges(): void }) {
    for (let round = 0; round < 6; round++) {
      await Promise.resolve();
      await new Promise((resolve) => setTimeout(resolve));
      fixture.detectChanges();
    }
  }

  function render() {
    const fixture = TestBed.createComponent(Host);
    fixture.detectChanges();
    const element = fixture.nativeElement as HTMLElement;
    const picker = () => element.querySelector('input[type="file"]') as HTMLInputElement;
    const zone = () => element.querySelector('.zone') as HTMLElement;
    const buttons = () => [...element.querySelectorAll('button')];
    const buttonNamed = (name: string) => buttons().find((candidate) => candidate.textContent?.trim() === name) as HTMLButtonElement;
    /** A person pressing a button: it is pressed, and what it did is drawn. */
    const press = (name: string) => {
      buttonNamed(name).click();
      fixture.detectChanges();
    };
    /** What choosing a file in the browser's chooser does: the input has the file, and says it changed. */
    const choose = async (file: File) => {
      Object.defineProperty(picker(), 'files', { configurable: true, value: [file] });
      picker().dispatchEvent(new Event('change', { bubbles: true }));
      await settle(fixture);
    };
    const drop = async (files: File[], types = ['Files']) => {
      const event = drag('drop', files, types);
      zone().dispatchEvent(event);
      await settle(fixture);
      return event;
    };
    return {
      fixture,
      host: fixture.componentInstance,
      element,
      picker,
      zone,
      buttons,
      buttonNamed,
      press,
      choose,
      drop,
      messages: () => [...element.querySelectorAll('.error')].map((error) => error.textContent?.trim()),
      announcement: () => element.querySelector('.status')?.textContent?.trim(),
      img: () => element.querySelector<HTMLImageElement>('.picture img'),
      text: (selector: string) => element.querySelector(selector)?.textContent?.trim(),
    };
  }

  describe('with nothing chosen', () => {
    it('is a group named by its label, with a way to choose and a place to drop', () => {
      const { zone, element, text, buttons } = render();

      expect(zone().getAttribute('role')).toBe('group');
      expect(element.querySelector('label')?.textContent).toContain('Logo');
      expect(zone().getAttribute('aria-labelledby')).toBe(element.querySelector('label')?.id);
      expect(text('.prompt')).toBe('or drop an image here');
      expect(buttons().map((button) => button.textContent?.trim())).toEqual(['Choose an image']);
    });

    it('says what it takes: the kinds, the most it weighs, and the most it measures', () => {
      const { fixture, host, element } = render();
      expect([...element.querySelectorAll('.meta')].map((line) => line.textContent?.trim())).toEqual(['PNG, JPEG or WebP, up to 1.0 MB and 1024 × 1024 pixels.']);

      host.maxWidth.set(null);
      host.maxHeight.set(null);
      host.maxBytes.set(4 * 1024 * 1024);
      fixture.detectChanges();

      expect([...element.querySelectorAll('.meta')].map((line) => line.textContent?.trim())).toEqual(['PNG, JPEG or WebP, up to 4.0 MB.']);
    });

    it('has the three kinds in the file chooser, and the field out of sight and out of the tab order', () => {
      const { picker } = render();

      expect(picker().accept).toBe('image/png,image/jpeg,image/webp');
      expect(picker().hidden).toBe(true);
      expect(picker().tabIndex).toBe(-1);
    });

    it('opens the file chooser from its button', () => {
      const { picker, buttonNamed } = render();
      const open = vi.spyOn(picker(), 'click');

      buttonNamed('Choose an image').click();

      expect(open).toHaveBeenCalledOnce();
    });

    it('does not take the focus to a field nobody can see: it goes to the button', () => {
      const fixture = TestBed.createComponent(Host);
      fixture.detectChanges();
      const control = fixture.debugElement.children[0].componentInstance as ImageUpload;

      control.focus();

      expect(document.activeElement?.textContent?.trim()).toBe('Choose an image');
    });
  });

  describe('choosing a picture', () => {
    it('takes a good one: it is the value, with a preview, its name, and what it measures and weighs', async () => {
      const { host, choose, img, text, buttons } = render();
      const file = fileOf(pngBytes(512, 256), 'logo.png', 'image/png');

      await choose(file);

      expect(host.control.value).toBe(file);
      expect(img()?.getAttribute('src')).toBe('blob:erp-test-1');
      expect(img()?.getAttribute('alt')).toBe('Preview of logo.png');
      expect(text('.name')).toBe('logo.png');
      expect(text('.side .meta')).toBe(`512 × 256 px · ${file.size} B`);
      expect(buttons().map((button) => button.textContent?.trim())).toEqual(['Replace', 'Remove']);
    });

    it('says so to a screen reader, politely', async () => {
      const { choose, announcement, element } = render();

      await choose(fileOf(pngBytes(512, 256), 'logo.png'));

      expect(announcement()).toMatch(/^Image added: logo\.png, \d+ B\.$/);
      expect(element.querySelector('.status')?.getAttribute('aria-live')).toBe('polite');
    });

    it('takes a JPEG and a WebP too, and a picture that has the pixels of the limit', async () => {
      const { host, choose } = render();

      await choose(fileOf(jpegBytes(1024, 1024), 'a.jpg'));
      expect(host.control.value?.name).toBe('a.jpg');

      await choose(fileOf(webpBytes(1, 1, 'lossy'), 'b.webp'));
      expect(host.control.value?.name).toBe('b.webp');
    });

    it('takes a picture by what it is, not by what it is called', async () => {
      const { host, choose } = render();

      await choose(fileOf(pngBytes(10, 10), 'logo.txt', 'text/plain'));

      expect(host.control.value?.name).toBe('logo.txt');
    });

    it('is touched, so that what is wrong shows at once', async () => {
      const { host, choose } = render();
      expect(host.control.touched).toBe(false);

      await choose(fileOf(TEXT, 'logo.png'));

      expect(host.control.touched).toBe(true);
    });

    it('lets the same file be chosen again, after it was taken away', async () => {
      const { picker, choose, press, host } = render();
      const file = fileOf(pngBytes(10, 10), 'logo.png');
      await choose(file);
      expect(picker().value).toBe('');

      press('Remove');
      await choose(file);

      expect(host.control.value).toBe(file);
    });

    it('replaces the file with another, and lets go of the first one\'s preview', async () => {
      const { host, choose, fixture } = render();
      await choose(fileOf(pngBytes(10, 10), 'one.png'));
      expect(revoked).toEqual([]);

      await choose(fileOf(pngBytes(20, 20), 'two.png'));
      fixture.detectChanges();

      expect(host.control.value?.name).toBe('two.png');
      expect(revoked).toEqual(['blob:erp-test-1']);
    });

    it('lets go of the preview when it goes', async () => {
      const { choose, fixture } = render();
      await choose(fileOf(pngBytes(10, 10), 'one.png'));

      fixture.destroy();

      expect(revoked).toEqual(['blob:erp-test-1']);
    });

    it('works where an address cannot be made for a file: no preview, and everything else', async () => {
      URL.createObjectURL = () => {
        throw new TypeError('not a file this environment knows');
      };
      const { host, choose, img, text } = render();

      await choose(fileOf(pngBytes(10, 10), 'logo.png'));

      expect(host.control.value?.name).toBe('logo.png');
      expect(img()).toBeNull();
      expect(text('.name')).toBe('logo.png');
    });
  });

  describe('a picture that is not taken', () => {
    it.each([
      ['a text file called a PNG', () => fileOf(TEXT, 'logo.png', 'image/png'), 'logo.png is not a PNG, JPEG or WebP image.'],
      ['a GIF', () => fileOf(GIF, 'spin.gif', 'image/gif'), 'spin.gif is not a PNG, JPEG or WebP image.'],
      ['an SVG with a script in it', () => fileOf(SVG, 'logo.svg', 'image/svg+xml'), 'logo.svg is not a PNG, JPEG or WebP image.'],
      ['a file with nothing in it', () => fileOf(new Uint8Array(), 'nothing.png', 'image/png'), 'nothing.png is empty.'],
      ['a picture too wide', () => fileOf(pngBytes(2000, 100), 'wide.png'), 'wide.png is 2000 × 100 pixels; the most is 1024 × 1024.'],
      ['a picture whose header is cut short', () => fileOf(pngBytes(10, 10).slice(0, 20), 'cut.png'), 'cut.png could not be read as an image.'],
    ])('says why %s is not taken, and leaves the value as it was', async (_name, make, message) => {
      const { host, choose, messages, zone } = render();

      await choose(make());

      expect(host.control.value).toBeNull();
      expect(messages()).toEqual([message]);
      expect(zone().hasAttribute('data-invalid')).toBe(true);
    });

    it('says a file that weighs too much is, with what it weighs and what the most is', async () => {
      const { fixture, host, choose, messages } = render();
      host.maxBytes.set(100);
      fixture.detectChanges();

      await choose(fileOf(new Uint8Array([...pngBytes(10, 10), ...new Uint8Array(500)]), 'heavy.png'));

      expect(messages()).toEqual([expect.stringMatching(/^heavy\.png is \d+(\.\d)? (B|KB); the most is 100 B\.$/)]);
    });

    it('makes the form invalid, with the words as the error, until a good picture is chosen', async () => {
      const { host, choose, messages } = render();

      await choose(fileOf(TEXT, 'logo.png'));
      expect(host.control.invalid).toBe(true);
      expect(host.control.errors).toEqual({ image: 'logo.png is not a PNG, JPEG or WebP image.' });

      await choose(fileOf(pngBytes(10, 10), 'logo.png'));
      expect(host.control.errors).toBeNull();
      expect(messages()).toEqual([]);
    });

    it('keeps the picture that was chosen when a bad one is tried, and says what is wrong with the bad one', async () => {
      const { host, choose, messages, text } = render();
      const good = fileOf(pngBytes(10, 10), 'good.png');
      await choose(good);

      await choose(fileOf(GIF, 'bad.gif'));

      expect(host.control.value).toBe(good);
      expect(text('.name')).toBe('good.png');
      expect(messages()).toEqual(['bad.gif is not a PNG, JPEG or WebP image.']);
    });

    it('is cleared by removing the picture, whatever it was', async () => {
      const { host, choose, press, messages } = render();
      await choose(fileOf(pngBytes(10, 10), 'good.png'));
      await choose(fileOf(GIF, 'bad.gif'));

      press('Remove');

      expect(messages()).toEqual([]);
      expect(host.control.errors).toBeNull();
    });

    it('is cleared when the form puts it back (reset)', async () => {
      const { host, choose, messages, fixture } = render();
      await choose(fileOf(GIF, 'bad.gif'));

      host.control.reset();
      fixture.detectChanges();

      expect(messages()).toEqual([]);
      expect(host.control.errors).toBeNull();
    });

    it('takes the check off the form when it goes', async () => {
      const { host, choose, fixture } = render();
      await choose(fileOf(GIF, 'bad.gif'));
      expect(host.control.errors).not.toBeNull();

      fixture.destroy();

      expect(host.control.errors).toBeNull();
    });
  });

  describe('dropping a picture', () => {
    it('shows that one can be dropped while one is over, and says so; when it goes away it is as it was', () => {
      const { zone, text, fixture } = render();

      const over = drag('dragover');
      zone().dispatchEvent(over);
      fixture.detectChanges();
      expect(over.defaultPrevented).toBe(true);
      expect(zone().hasAttribute('data-dragging')).toBe(true);
      expect(text('.prompt')).toBe('Drop the image to use it');

      zone().dispatchEvent(drag('dragleave', [], ['Files'], document.body));
      fixture.detectChanges();
      expect(zone().hasAttribute('data-dragging')).toBe(false);
      expect(text('.prompt')).toBe('or drop an image here');
    });

    it('is not left when the pointer only moves between the parts of the zone', () => {
      const { zone, fixture, element } = render();
      zone().dispatchEvent(drag('dragover'));

      zone().dispatchEvent(drag('dragleave', [], ['Files'], element.querySelector('.side')));
      fixture.detectChanges();

      expect(zone().hasAttribute('data-dragging')).toBe(true);
    });

    it('takes a good picture that is dropped, as if it had been chosen, and stops the browser opening it', async () => {
      const { host, drop, zone } = render();
      const file = fileOf(pngBytes(100, 100), 'logo.png');

      const event = await drop([file]);

      expect(event.defaultPrevented).toBe(true);
      expect(host.control.value).toBe(file);
      expect(zone().hasAttribute('data-dragging')).toBe(false);
    });

    it('says why when what is dropped is not a picture', async () => {
      const { host, drop, messages } = render();

      await drop([fileOf(TEXT, 'notes.txt')]);

      expect(host.control.value).toBeNull();
      expect(messages()).toEqual(['notes.txt is not a PNG, JPEG or WebP image.']);
    });

    it('takes the first of several, and says only one can be used', async () => {
      const { host, drop, announcement } = render();
      const first = fileOf(pngBytes(10, 10), 'first.png');

      await drop([first, fileOf(pngBytes(10, 10), 'second.png')]);

      expect(host.control.value).toBe(first);
      expect(announcement()).toContain('Only one image can be used, so the first was taken.');
    });

    it('leaves alone what is dragged that is not a file (text, a link)', () => {
      const { zone, fixture } = render();

      const event = drag('dragover', [], ['text/plain']);
      zone().dispatchEvent(event);
      fixture.detectChanges();

      expect(event.defaultPrevented).toBe(false);
      expect(zone().hasAttribute('data-dragging')).toBe(false);
    });

    it('ignores a drop that is nothing to take', async () => {
      const { host, drop } = render();

      await drop([]);

      expect(host.control.value).toBeNull();
    });
  });

  describe('taking it away', () => {
    it('empties the control, says so, and tells the screen', async () => {
      const { host, choose, press, announcement, buttons } = render();
      await choose(fileOf(pngBytes(10, 10), 'logo.png'));

      press('Remove');

      expect(host.control.value).toBeNull();
      expect(host.removedCount()).toBe(1);
      expect(announcement()).toBe('Image removed.');
      expect(buttons().map((button) => button.textContent?.trim())).toEqual(['Choose an image']);
    });
  });

  describe('a picture that is already in use', () => {
    function inUse() {
      const view = render();
      view.host.currentUrl.set('/api/v1/public/media/7');
      view.host.currentName.set('company-logo.png');
      view.fixture.detectChanges();
      return view;
    }

    it('is shown as a chosen file is, with its name, and the way to replace or remove it', () => {
      const { img, text, buttons } = inUse();

      expect(img()?.getAttribute('src')).toBe('/api/v1/public/media/7');
      expect(img()?.getAttribute('alt')).toBe('The image in use');
      expect(text('.name')).toBe('company-logo.png');
      expect(buttons().map((button) => button.textContent?.trim())).toEqual(['Replace', 'Remove']);
    });

    it('is taken away by the screen, which is told, while the control itself holds no file', () => {
      const { host, press } = inUse();

      press('Remove');

      expect(host.removedCount()).toBe(1);
      expect(host.control.value).toBeNull();
    });

    it('gives way to the file that is chosen, which is the one to be sent', async () => {
      const { host, choose, img } = inUse();
      const file = fileOf(pngBytes(10, 10), 'new.png');

      await choose(file);

      expect(host.control.value).toBe(file);
      expect(img()?.getAttribute('src')).toBe('blob:erp-test-1');
    });
  });

  describe('being busy', () => {
    it('shows a spinner over the picture, says so, and switches the buttons off', async () => {
      const { fixture, host, choose, element, buttons, zone } = render();
      await choose(fileOf(pngBytes(10, 10), 'logo.png'));

      host.busy.set(true);
      fixture.detectChanges();

      expect(element.querySelector('.busy erp-spinner')?.getAttribute('aria-label')).toBe('Sending the image');
      expect(zone().getAttribute('aria-busy')).toBe('true');
      expect(buttons().every((button) => button.getAttribute('aria-disabled') === 'true' || button.disabled)).toBe(true);
    });

    it('takes nothing while it is busy, however it is offered', async () => {
      const { fixture, host, choose, drop, picker, buttonNamed } = render();
      host.busy.set(true);
      fixture.detectChanges();
      const open = vi.spyOn(picker(), 'click');

      await choose(fileOf(pngBytes(10, 10), 'logo.png'));
      await drop([fileOf(pngBytes(10, 10), 'logo.png')]);
      buttonNamed('Choose an image').click();
      expect(open).not.toHaveBeenCalled();

      expect(host.control.value).toBeNull();
    });
  });

  describe('what the server said', () => {
    it('is shown under the control, in its own words, and marks it', () => {
      const { fixture, host, messages, zone } = render();

      host.error.set('That image is not allowed: it is a lookalike.');
      fixture.detectChanges();

      expect(messages()).toEqual(['That image is not allowed: it is a lookalike.']);
      expect(zone().hasAttribute('data-invalid')).toBe(true);

      host.error.set(null);
      fixture.detectChanges();
      expect(messages()).toEqual([]);
    });

    it('is after what the form says, when both have something to say', async () => {
      const { host, fixture, choose, messages } = render();
      host.error.set('Try again later.');
      await choose(fileOf(GIF, 'bad.gif'));
      fixture.detectChanges();

      expect(messages()).toEqual(['bad.gif is not a PNG, JPEG or WebP image.', 'Try again later.']);
    });
  });

  describe('as a form control', () => {
    it('says a picture is required, once it has been tried and left, when the form says so', async () => {
      const { host, fixture, messages, element } = render();
      host.control.setValidators([Validators.required]);
      host.control.updateValueAndValidity();
      host.control.markAsTouched();
      fixture.detectChanges();

      expect(messages()).toEqual(['Logo is required.']);
      expect(element.querySelector('label')?.textContent).toContain('required');
    });

    it('is switched off by the form, wholly', async () => {
      const { host, fixture, drop, buttons, zone } = render();
      host.control.disable();
      fixture.detectChanges();

      await drop([fileOf(pngBytes(10, 10), 'logo.png')]);

      expect(host.control.value).toBeNull();
      expect(buttons().every((button) => button.getAttribute('aria-disabled') === 'true' || button.disabled)).toBe(true);
      expect(zone().hasAttribute('data-disabled')).toBe(true);
    });

    it('shows what the form sets', () => {
      const { host, fixture, text, img } = render();

      host.control.setValue(fileOf(pngBytes(300, 200), 'set.png'));
      fixture.detectChanges();

      expect(text('.name')).toBe('set.png');
      expect(img()?.getAttribute('src')).toBe('blob:erp-test-1');
    });

    it('shows a hint, and ties it to the group', () => {
      const { host, fixture, zone, element } = render();

      host.hint.set('Square works best.');
      fixture.detectChanges();

      expect(element.querySelector('.hint')?.textContent?.trim()).toBe('Square works best.');
      expect(zone().getAttribute('aria-describedby')).toBe(element.querySelector('.hint')?.id);
    });
  });

  describe('read-only', () => {
    it('is the picture and its name, flat, with nothing to press', () => {
      const { fixture, host, element } = render();
      host.control.setValue(fileOf(pngBytes(10, 10), 'logo.png'));
      host.readonly.set(true);
      fixture.detectChanges();

      expect(element.querySelector('button')).toBeNull();
      expect(element.querySelector('.thumb')?.getAttribute('alt')).toBe('Preview of logo.png');
      expect(element.querySelector('.value')?.textContent?.trim()).toBe('logo.png');
    });

    it('is the same in a modal that shows a record', () => {
      TestBed.resetTestingModule();
      TestBed.configureTestingModule({ providers: [{ provide: ModalRef, useValue: { mode: 'view' } }] });
      const { element } = render();

      expect(element.querySelector('button')).toBeNull();
    });
  });

  describe('a choice that was overtaken', () => {
    it('is not heard when another has been made since', async () => {
      const { host, choose } = render();
      const slow = fileOf(pngBytes(10, 10), 'slow.png');
      const slice = slow.slice.bind(slow);
      let release!: () => void;
      const gate = new Promise<void>((resolve) => (release = resolve));
      slow.slice = (...args: Parameters<Blob['slice']>) => {
        const part = slice(...args);
        const read = part.arrayBuffer.bind(part);
        // The same bytes, but not until the other file has been chosen.
        part.arrayBuffer = async () => {
          await gate;
          return read();
        };
        return part;
      };

      const first = choose(slow);
      await choose(fileOf(pngBytes(20, 20), 'fast.png'));
      release();
      await first;

      expect(host.control.value?.name).toBe('fast.png');
    });
  });

  describe('without a form', () => {
    it('works with [(value)], and says what is wrong with a file by itself', async () => {
      const fixture = TestBed.createComponent(PlainHost);
      fixture.detectChanges();
      const element = fixture.nativeElement as HTMLElement;
      const picker = element.querySelector('input[type="file"]') as HTMLInputElement;
      const pick = async (file: File) => {
        Object.defineProperty(picker, 'files', { configurable: true, value: [file] });
        picker.dispatchEvent(new Event('change', { bubbles: true }));
        await settle(fixture);
      };

      await pick(fileOf(TEXT, 'notes.png'));
      expect(fixture.componentInstance.file()).toBeNull();
      expect(element.querySelector('.error')?.textContent?.trim()).toBe('notes.png is not a PNG, JPEG or WebP image.');

      const good = fileOf(pngBytes(10, 10), 'logo.png');
      await pick(good);
      expect(fixture.componentInstance.file()).toBe(good);
      expect(element.querySelector('.error')).toBeNull();
      expect(element.querySelector('.zone')?.getAttribute('aria-label')).toBe('Background');
    });
  });

  describe('accessibility', () => {
    it('has no violations: empty, with a picture, invalid, busy, with the server\'s words, in use, read-only and switched off', async () => {
      const { host, fixture, element, choose } = render();
      await expectNoAxeViolations(element);

      await choose(fileOf(pngBytes(10, 10), 'logo.png'));
      await expectNoAxeViolations(element);

      await choose(fileOf(GIF, 'bad.gif'));
      await expectNoAxeViolations(element);

      host.busy.set(true);
      fixture.detectChanges();
      await expectNoAxeViolations(element);

      host.busy.set(false);
      host.error.set('The server did not like it.');
      fixture.detectChanges();
      await expectNoAxeViolations(element);

      host.control.setValue(null);
      host.error.set(null);
      host.currentUrl.set('/media/1');
      host.currentName.set('in-use.png');
      fixture.detectChanges();
      await expectNoAxeViolations(element);

      host.control.disable();
      fixture.detectChanges();
      await expectNoAxeViolations(element);

      host.control.enable();
      host.readonly.set(true);
      fixture.detectChanges();
      await expectNoAxeViolations(element);
    });

    it('can be used with the keyboard alone: its buttons are the tab stops, and the file field is not', async () => {
      const { choose, element } = render();
      await choose(fileOf(pngBytes(10, 10), 'logo.png'));

      const stops = [...element.querySelectorAll<HTMLElement>('input, button')].filter((candidate) => candidate.tabIndex >= 0 && !candidate.hidden);
      expect(stops.map((stop) => stop.textContent?.trim())).toEqual(['Replace', 'Remove']);
    });
  });
});
