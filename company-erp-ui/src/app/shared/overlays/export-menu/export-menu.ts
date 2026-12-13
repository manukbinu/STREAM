import { Component, computed, inject, input, signal } from '@angular/core';
import { Icon } from '../../components/icon/icon';
import type { IconName } from '../../components/icon/icons';
import { fillText } from '../../data/format';
import { FILE_EXPORTER, type ExportParams } from '../../files/file-exporter';
import { PERMISSION_CHECKER } from '../../permissions/permission';
import { UI_TEXT } from '../../ui-text';
import { MenuButton, type MenuItem } from '../menu-button/menu-button';
import { NotificationService } from '../toast/notification-service';

type Action = 'print' | 'pdf' | 'xlsx';

/** How long a toast that says what could not be made stays: the words may say how to narrow a list, which takes a moment to read. */
const FAILURE_MS = 12_000;

/** Paging is not part of a file: every row is taken. */
const PAGING = ['page', 'pageSize'];

/**
 * Print, and download as PDF or as Excel, what a list shows or one record holds. One menu in the place where a screen puts its actions:
 *
 * ```html
 * <erp-export-menu erpListActions url="/api/v1/procurement/items" subject="items" fileName="Items" [params]="query.params"
 *                  printPermission="procurement.basic.items.item.print" exportPermission="procurement.basic.items.item.export" />
 * ```
 *
 *  - **What is in the menu follows what the person may do:** Print needs the print right, the two downloads the export right; the whole menu is not
 *    there when they have neither. (The server refuses what is not allowed all the same.)
 *  - **What is made is what the list shows.** `params` is read at the moment of the click, not before, so it is the search, the filters and the sort of that
 *    moment, whatever the person changed since the page was drawn; a signal does for it (`query.params`). Paging is left out: every row is taken.
 *  - **Print** opens the PDF in a tab of its own; when the browser would not open one, the PDF is saved instead, and the person is told. **Download** saves the
 *    file under the name the server gives it. A file that could not be made says why in a toast, in the server's words (a list that is too long says how
 *    long it is and to narrow it), and nothing is cut.
 *  - **While one is being made** the menu says so, the entries wait, and a screen reader hears it.
 */
@Component({
  selector: 'erp-export-menu',
  imports: [Icon, MenuButton],
  template: `
    @if (visible()) {
      <erp-menu-button variant="ghost" placement="bottom-end" [label]="name()" [items]="items()" (itemSelected)="choose($event)">
        <erp-icon name="printer" size="sm" />
        {{ busy() === null ? text.exportMenu : text.exportWorking }}
        <erp-icon name="chevron-down" size="sm" />
      </erp-menu-button>
      <span class="visually-hidden" role="status">{{ announcement() }}</span>
    }
  `,
  styles: `
    :host {
      display: inline-flex;
    }

    .visually-hidden {
      position: absolute;
      inline-size: 1px;
      block-size: 1px;
      margin: -1px;
      padding: 0;
      overflow: hidden;
      border: 0;
      white-space: nowrap;
      clip-path: inset(50%);
    }
  `,
})
export class ExportMenu {
  protected readonly text = inject(UI_TEXT);
  private readonly permissions = inject(PERMISSION_CHECKER);
  private readonly exporter = inject(FILE_EXPORTER);
  private readonly notifications = inject(NotificationService);

  /** The address of the list or the record: `/api/v1/procurement/items`. The menu adds `/print` and `/export`. */
  readonly url = input.required<string>();
  /** What the list shows now: its search, filters and sort. A function, read when the person chooses, so it is never out of date (a signal is one). */
  readonly params = input<() => ExportParams>(() => ({}));
  /** The right to print, and the right to export: what is missing is not offered. Left out, it is not asked. */
  readonly printPermission = input<string | undefined>(undefined);
  readonly exportPermission = input<string | undefined>(undefined);
  /** What is printed, for the name of the menu: "items" makes "Print or export items". */
  readonly subject = input<string | undefined>(undefined);
  /** The name a file gets when the server names none: "Items" makes Items.pdf and Items.xlsx. */
  readonly fileName = input('Export');

  protected readonly busy = signal<Action | null>(null);
  protected readonly announcement = signal('');

  private readonly mayPrint = computed(() => this.printPermission() === undefined || this.permissions.can(this.printPermission() as string));
  private readonly mayExport = computed(() => this.exportPermission() === undefined || this.permissions.can(this.exportPermission() as string));
  protected readonly visible = computed(() => this.mayPrint() || this.mayExport());
  protected readonly name = computed(() => {
    const subject = this.subject();
    return subject ? fillText(this.text.exportMenuNamed, { subject }) : this.text.exportMenu;
  });

  protected readonly items = computed<readonly MenuItem[]>(() => {
    const busy = this.busy();
    const entry = (id: Action, label: string, icon: IconName, separated = false): MenuItem => ({
      id,
      label,
      icon,
      disabled: busy !== null,
      description: busy === id ? this.text.exportWorking : undefined,
      separatorBefore: separated,
    });

    const items: MenuItem[] = [];
    if (this.mayPrint()) {
      items.push(entry('print', this.text.exportPrint, 'printer'));
    }
    if (this.mayExport()) {
      items.push(entry('pdf', this.text.exportPdf, 'file-text', items.length > 0), entry('xlsx', this.text.exportExcel, 'table'));
    }
    return items;
  });

  protected async choose(id: string): Promise<void> {
    if (this.busy() !== null || (id !== 'print' && id !== 'pdf' && id !== 'xlsx')) {
      return;
    }

    // What the list shows at this moment: not what it showed when the page was drawn.
    const asked: Record<string, string | number | boolean | null | undefined> = { ...this.params()() };
    for (const name of PAGING) {
      delete asked[name];
    }
    const base = this.url();
    const stem = this.fileName();

    this.busy.set(id);
    this.announcement.set(this.text.exportWorking);
    try {
      if (id === 'print') {
        const shown = await this.exporter.openInNewTab(`${base}/print`, `${stem}.pdf`, asked);
        if (shown === 'saved') {
          this.notifications.warning(this.text.exportBlocked);
        }
      } else {
        const saved = await this.exporter.download(`${base}/export`, `${stem}.${id}`, { ...asked, format: id });
        this.notifications.success(fillText(this.text.exportSaved, { name: saved }));
      }
    } catch (error) {
      // The words are the server's own (a list that is too long says how long and to narrow it), because they are what tells the person what to do.
      const words = error instanceof Error && error.message !== '' ? error.message : this.text.exportFailed;
      this.notifications.error(words, { duration: FAILURE_MS });
    } finally {
      this.busy.set(null);
      this.announcement.set('');
    }
  }
}
