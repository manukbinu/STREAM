import { Service, inject } from '@angular/core';
import { ApiError, ITEM_CREATOR, type MadeItem } from '@erp/core';
import { ConfirmService, NotificationService, PERMISSION_CHECKER } from '@erp/ui';
import { firstValueFrom } from 'rxjs';
import { MAKE_ITEMS_PERMISSION } from './rfq-line-dialog';
import { missingItems, newItemRequestOf, rfqUpdateWithItems, type RfqDetail } from './rfq-models';
import { RfqsApi } from './rfqs-api';

/** How an import's items came out: how many were made, and how many lines still have no item. */
export interface NewItemsOutcome {
  readonly made: number;
  readonly left: number;
}

const NOTHING: NewItemsOutcome = { made: 0, left: 0 };

/**
 * Completes an RFQ that was made from a customer's files: every line whose item the company does not have yet gets its item made in the item's own window, one
 * window after another, each started with what the file said of it (the name, the specification, the unit, the manufacturer and its part number, the customer's
 * number for it). What the file did not say (the category, the suppliers, the rest) is for the person to fill in before they save. When the last window has been
 * saved, the RFQ is saved once with every new item named on its lines, so that nothing is left for the RFQ's own window to ask.
 *
 * Closing a window without saving leaves its line without an item, as it was before; when more windows are waiting the person is asked whether to go on to the
 * next or to stop here. Nothing is asked of a person who may not make items, nor where the application cannot open the window (it then does nothing, and the RFQ
 * opens as it always did). The window is the Procurement feature's, reached through `ITEM_CREATOR` (docs/adr/0053).
 *
 * It is asked for in two places: by the RFQ list, right after an import, and by the RFQ's own window, whose "Add the missing items" takes the same road for the lines that
 * were left without an item (a window that was closed, a person who could not make items then, an RFQ that was typed).
 */
@Service()
export class RfqNewItems {
  private readonly api = inject(RfqsApi);
  private readonly creator = inject(ITEM_CREATOR, { optional: true });
  private readonly permissions = inject(PERMISSION_CHECKER);
  private readonly confirm = inject(ConfirmService);
  private readonly notifications = inject(NotificationService);

  /** Whether the application can open the window an item is added in and the person may make items. Where not, nothing that asks for the windows is offered. */
  canMake(): boolean {
    return this.creator !== null && this.permissions.can(MAKE_ITEMS_PERMISSION);
  }

  /**
   * Makes the items the RFQ's lines still lack, if the person may. `stillHere` says whether the screen that asked is still open: a window is not opened for a
   * screen that has gone.
   */
  async complete(rfqId: number, stillHere: () => boolean = () => true): Promise<NewItemsOutcome> {
    const creator = this.creator;
    if (creator === null || !this.canMake()) {
      return NOTHING;
    }

    const rfq = await this.read(rfqId);
    if (rfq === null || !rfq.isChangeable) {
      return NOTHING;
    }

    const missing = missingItems(rfq.lines);
    const lacking = missing.reduce((count, one) => count + one.lines.length, 0);
    const made = new Map<number, MadeItem>();

    for (const [index, one] of missing.entries()) {
      if (!stillHere()) {
        break;
      }

      let item: MadeItem | undefined;
      try {
        item = await creator.create(newItemRequestOf(one, rfq, index + 1, missing.length));
      } catch {
        this.notifications.error('The window to add an item could not be opened. Try again, or add the items from Items.');
        break;
      }

      if (item !== undefined) {
        for (const line of one.lines) {
          made.set(line.id, item);
        }
        continue;
      }

      // The window was closed without saving: this line keeps no item. If more are waiting, the person says whether to go on to them.
      const waiting = missing.length - index - 1;
      if (waiting > 0 && stillHere() && !(await this.goOn(waiting))) {
        break;
      }
    }

    if (made.size === 0) {
      return { made: 0, left: lacking };
    }

    if (!(await this.name(rfqId, made))) {
      return { made: new Set([...made.values()].map((item) => item.id)).size, left: lacking };
    }

    const items = new Set([...made.values()].map((item) => item.id)).size;
    this.notifications.success(`${items} ${items === 1 ? 'item' : 'items'} added and named on the lines.`);
    return { made: items, left: lacking - made.size };
  }

  /** Whether to show the next item's window after this one was closed without saving: the answer that is not "go on" stops here. */
  private goOn(waiting: number): Promise<boolean> {
    return this.confirm.ask({
      title: 'Leave this item for later?',
      message: `The line stays on the RFQ without an item. ${waiting} more ${waiting === 1 ? 'item is' : 'items are'} waiting.`,
      confirmLabel: 'Show the next item',
      cancelLabel: 'Stop here',
      emphasis: 'cancel',
    });
  }

  private async read(rfqId: number): Promise<RfqDetail | null> {
    try {
      return await firstValueFrom(this.api.get(rfqId));
    } catch {
      // The RFQ is opened all the same, and its own window says why it cannot be read.
      return null;
    }
  }

  /** Saves the RFQ as it is now with the new items named on their lines. Says so, and why, when it cannot: the items are made all the same. */
  private async name(rfqId: number, made: ReadonlyMap<number, MadeItem>): Promise<boolean> {
    try {
      const fresh = await firstValueFrom(this.api.get(rfqId));
      await firstValueFrom(this.api.update(rfqId, rfqUpdateWithItems(fresh, made)));
      return true;
    } catch (error) {
      const why = ApiError.from(error).message.trim();
      this.notifications.error(`The items were added, but they could not be named on the RFQ's lines: ${why}${/[.!?]$/.test(why) ? '' : '.'} Choose them on the lines.`);
      return false;
    }
  }
}
