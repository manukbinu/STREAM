import { Component, signal } from '@angular/core';
import { TestBed } from '@angular/core/testing';
import { afterEach, beforeEach, vi } from 'vitest';
import { expectNoAxeViolations } from '../../../../testing/axe';
import { FILE_EXPORTER, type ExportParams, type FileExporter } from '../../files/file-exporter';
import { PERMISSION_CHECKER } from '../../permissions/permission';
import { NotificationService } from '../toast/notification-service';
import { ExportMenu } from './export-menu';

const PRINT = 'demo.items.print';
const EXPORT = 'demo.items.export';

@Component({
  imports: [ExportMenu],
  template: `
    <erp-export-menu
      url="/api/v1/procurement/items"
      subject="items"
      fileName="Items"
      [params]="params"
      [printPermission]="printPermission()"
      [exportPermission]="exportPermission()"
    />
  `,
})
class Host {
  readonly query = signal<ExportParams>({ page: 3, pageSize: 25, sortBy: 'code', sortDirection: 'asc', search: 'bolt', status: 'all', productGroupId: 4 });
  readonly params = () => this.query();
  readonly printPermission = signal<string | undefined>(PRINT);
  readonly exportPermission = signal<string | undefined>(EXPORT);
}

describe('ExportMenu', () => {
  const download = vi.fn<FileExporter['download']>();
  const openInNewTab = vi.fn<FileExporter['openInNewTab']>();
  const rights = signal<readonly string[]>([PRINT, EXPORT]);

  beforeEach(() => {
    rights.set([PRINT, EXPORT]);
    download.mockReset().mockImplementation((_url, fallback) => Promise.resolve(fallback));
    openInNewTab.mockReset().mockResolvedValue('opened');
    TestBed.configureTestingModule({
      providers: [
        { provide: FILE_EXPORTER, useValue: { download, openInNewTab } },
        { provide: PERMISSION_CHECKER, useValue: { can: (code: string) => rights().includes(code) } },
      ],
    });
  });

  afterEach(async () => {
    document.dispatchEvent(new KeyboardEvent('keydown', { key: 'Escape', bubbles: true }));
    await settle();
    document.body.innerHTML = '';
  });

  async function settle() {
    for (let round = 0; round < 8; round++) {
      TestBed.tick();
      await Promise.resolve();
    }
  }

  async function render() {
    const fixture = TestBed.createComponent(Host);
    document.body.append(fixture.nativeElement);
    fixture.detectChanges();
    await settle();
    return { fixture, host: fixture.componentInstance, element: fixture.nativeElement as HTMLElement };
  }

  const trigger = (element: HTMLElement) => element.querySelector<HTMLButtonElement>('erp-menu-button button.trigger');
  const entries = () => [...document.querySelectorAll<HTMLButtonElement>('.cdk-overlay-container [role="menuitem"]')];
  const words = (node: Element | null) => (node?.textContent ?? '').replace(/\s+/g, ' ').trim();
  const toasts = () => TestBed.inject(NotificationService).toasts().map((toast) => [toast.tone, toast.message]);

  async function open(element: HTMLElement) {
    (trigger(element) as HTMLButtonElement).click();
    await settle();
  }

  async function choose(name: string) {
    (entries().find((entry) => words(entry).startsWith(name)) as HTMLButtonElement).click();
    await settle();
  }

  describe('the menu', () => {
    it('is named for what it prints, offers Print and the two downloads, and says it opens a menu', async () => {
      const { element } = await render();

      expect(trigger(element)?.getAttribute('aria-label')).toBe('Print or export items');
      expect(trigger(element)?.getAttribute('aria-haspopup')).toBe('menu');
      expect(words(trigger(element))).toContain('Print or export');
      await open(element);
      expect(entries().map((entry) => words(entry))).toEqual(['Print', 'Download PDF', 'Download Excel']);
    });

    it('offers only what the person may do: Print for the print right, the downloads for the export right', async () => {
      rights.set([PRINT]);
      const printOnly = await render();
      await open(printOnly.element);
      expect(entries().map((entry) => words(entry))).toEqual(['Print']);
      printOnly.fixture.destroy();
      document.body.innerHTML = '';
      TestBed.resetTestingModule();

      TestBed.configureTestingModule({
        providers: [
          { provide: FILE_EXPORTER, useValue: { download, openInNewTab } },
          { provide: PERMISSION_CHECKER, useValue: { can: (code: string) => code === EXPORT } },
        ],
      });
      const exportOnly = await render();
      await open(exportOnly.element);
      expect(entries().map((entry) => words(entry))).toEqual(['Download PDF', 'Download Excel']);
    });

    it('is not there when the person may neither print nor export, and is there as soon as they may', async () => {
      rights.set([]);
      const { element } = await render();
      expect(element.querySelector('erp-menu-button')).toBeNull();

      rights.set([EXPORT]);
      await settle();

      expect(element.querySelector('erp-menu-button')).not.toBeNull();
    });

    it('asks for no right that it was not told of', async () => {
      rights.set([]);
      const { fixture, host, element } = await render();
      host.printPermission.set(undefined);
      host.exportPermission.set(undefined);
      fixture.detectChanges();
      await settle();

      await open(element);
      expect(entries().map((entry) => words(entry))).toEqual(['Print', 'Download PDF', 'Download Excel']);
    });

    it('is named "Print or export" when it has no subject', async () => {
      TestBed.resetTestingModule();
      TestBed.configureTestingModule({
        providers: [
          { provide: FILE_EXPORTER, useValue: { download, openInNewTab } },
          { provide: PERMISSION_CHECKER, useValue: { can: () => true } },
        ],
      });

      @Component({ imports: [ExportMenu], template: '<erp-export-menu url="/api/v1/x" />' })
      class Bare {}
      const fixture = TestBed.createComponent(Bare);
      document.body.append(fixture.nativeElement);
      fixture.detectChanges();
      await settle();

      expect(trigger(fixture.nativeElement as HTMLElement)?.getAttribute('aria-label')).toBe('Print or export');
    });
  });

  describe('Print', () => {
    it('opens the PDF in a tab of its own, for what the list shows now, without its paging, and says nothing when it opened', async () => {
      const { element } = await render();
      await open(element);

      await choose('Print');

      expect(openInNewTab).toHaveBeenCalledExactlyOnceWith('/api/v1/procurement/items/print', 'Items.pdf', { sortBy: 'code', sortDirection: 'asc', search: 'bolt', status: 'all', productGroupId: 4 });
      expect(download).not.toHaveBeenCalled();
      expect(toasts()).toEqual([]);
    });

    it('says that the PDF was saved instead when the browser would not open a tab', async () => {
      openInNewTab.mockResolvedValue('saved');
      const { element } = await render();
      await open(element);

      await choose('Print');

      expect(toasts()).toEqual([['warning', 'Your browser did not open a new tab, so the PDF was saved instead. Allow pop-ups from this site to print from here.']]);
    });
  });

  describe('Download', () => {
    it('asks for the PDF with its format, saves it, and says what it was saved as', async () => {
      download.mockResolvedValue('Items 2026-12-13.pdf');
      const { element } = await render();
      await open(element);

      await choose('Download PDF');

      expect(download).toHaveBeenCalledExactlyOnceWith('/api/v1/procurement/items/export', 'Items.pdf', { sortBy: 'code', sortDirection: 'asc', search: 'bolt', status: 'all', productGroupId: 4, format: 'pdf' });
      expect(toasts()).toEqual([['success', 'Saved as Items 2026-12-13.pdf.']]);
    });

    it('asks for the Excel file with its format and its own name', async () => {
      const { element } = await render();
      await open(element);

      await choose('Download Excel');

      expect(download).toHaveBeenCalledExactlyOnceWith('/api/v1/procurement/items/export', 'Items.xlsx', expect.objectContaining({ format: 'xlsx' }));
    });
  });

  describe('what the list shows', () => {
    it('is read when the person chooses, not when the page was drawn', async () => {
      const { host, element } = await render();
      host.query.set({ page: 1, pageSize: 10, search: 'valve', status: 'active' });
      await settle();
      await open(element);

      await choose('Download PDF');

      expect(download).toHaveBeenCalledWith('/api/v1/procurement/items/export', 'Items.pdf', { search: 'valve', status: 'active', format: 'pdf' });
    });

    it('is read afresh each time', async () => {
      const { host, element } = await render();
      await open(element);
      await choose('Print');
      host.query.set({ search: 'nut' });
      await open(element);
      await choose('Print');

      expect(openInNewTab.mock.calls.map((call) => call[2])).toEqual([{ sortBy: 'code', sortDirection: 'asc', search: 'bolt', status: 'all', productGroupId: 4 }, { search: 'nut' }]);
    });
  });

  describe('while it works', () => {
    it('says so on the menu and in the entry, switches the entries off, and tells a screen reader', async () => {
      let finish: (name: string) => void = () => undefined;
      download.mockReturnValue(new Promise((resolve) => (finish = resolve)));
      const { element } = await render();
      await open(element);
      await choose('Download PDF');

      expect(words(trigger(element))).toContain('Working…');
      expect(element.querySelector('[role="status"]')?.textContent).toContain('Working…');
      await open(element);
      expect(entries().every((entry) => entry.disabled || entry.getAttribute('aria-disabled') === 'true')).toBe(true);
      expect(words(entries().find((entry) => words(entry).startsWith('Download PDF')) ?? null)).toContain('Working…');

      finish('Items.pdf');
      await settle();
      expect(words(trigger(element))).toContain('Print or export');
      expect(element.querySelector('[role="status"]')?.textContent?.trim()).toBe('');
    });

    it('makes one file at a time', async () => {
      let finish: (name: string) => void = () => undefined;
      download.mockReturnValue(new Promise((resolve) => (finish = resolve)));
      const { element } = await render();
      await open(element);
      await choose('Download PDF');
      await open(element);
      await choose('Download Excel');

      expect(download).toHaveBeenCalledTimes(1);
      finish('Items.pdf');
      await settle();
    });
  });

  describe('when it cannot be made', () => {
    it('says why in the server\'s words, which say how long the list is and to narrow it, and goes back to what it was', async () => {
      const long = 'The list has 12,000 rows, and at most 5,000 can be put in a file. Narrow it by search or by the filters.';
      download.mockRejectedValue(new Error(long));
      const { element } = await render();
      await open(element);

      await choose('Download Excel');

      expect(toasts()).toEqual([['danger', long]]);
      expect(words(trigger(element))).toContain('Print or export');
    });

    it('says why for a print too', async () => {
      openInNewTab.mockRejectedValue(new Error('You do not have permission to do this.'));
      const { element } = await render();
      await open(element);

      await choose('Print');

      expect(toasts()).toEqual([['danger', 'You do not have permission to do this.']]);
    });

    it('says so in its own words when what failed has none', async () => {
      download.mockRejectedValue('nothing');
      const { element } = await render();
      await open(element);

      await choose('Download PDF');

      expect(toasts()).toEqual([['danger', 'That could not be made. Try again in a moment.']]);
    });

    it('can be tried again at once', async () => {
      download.mockRejectedValueOnce(new Error('It failed.'));
      const { element } = await render();
      await open(element);
      await choose('Download PDF');
      await open(element);
      await choose('Download PDF');

      expect(download).toHaveBeenCalledTimes(2);
    });
  });

  describe('for everybody', () => {
    it('has nothing an accessibility check can fault: shut, open, working, and with nothing to offer', async () => {
      const { element } = await render();
      await expectNoAxeViolations(element);

      await open(element);
      await expectNoAxeViolations(document.body);

      rights.set([]);
      await settle();
      await expectNoAxeViolations(document.body);
    });
  });
});
