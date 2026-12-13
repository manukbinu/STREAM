import { Component, Injector, afterNextRender, inject } from '@angular/core';
import { Router } from '@angular/router';
import { InboxStore, WorkingContextStore, safeReturnUrl, type ContextChangeResult, type InboxNotification } from '@erp/core';
import { InboxBell, NotificationService } from '@erp/ui';

/**
 * The bell in the top bar: the library's `erp-inbox-bell`, given what the signed-in person was told (`InboxStore`), and what happens when they choose one.
 *
 * Choosing a notification does four things, in this order:
 *  1. It is read: the person has seen it, whatever happens next (the server is told while they are taken there).
 *  2. When it was made for another company, or for another branch of this one, the person starts working there (the working context): the server may
 *     refuse (their access changed), and then they are told why and stay where they are.
 *  3. The page is given a moment to be drawn for the new company or branch. The context's coordinator closes what was open and drops `?view=` and `?edit=` from
 *     the address when it changes; going to the record before that would be undone by it.
 *  4. They are taken to where it leads (`link`, an address inside the application: anything else is not followed).
 */
@Component({
  selector: 'erp-inbox-menu',
  imports: [InboxBell],
  template: `
    <erp-inbox-bell
      [items]="inbox.items()"
      [unreadCount]="inbox.unreadCount()"
      [loading]="inbox.loading()"
      [error]="inbox.error()"
      (opened)="inbox.load()"
      (retry)="inbox.load()"
      (itemSelected)="open($event)"
      (markAllRead)="inbox.markAllRead()"
    />
  `,
  styles: ':host { display: inline-flex; }',
})
export class InboxMenu {
  protected readonly inbox = inject(InboxStore);
  private readonly context = inject(WorkingContextStore);
  private readonly router = inject(Router);
  private readonly notifications = inject(NotificationService);
  private readonly injector = inject(Injector);

  protected async open(item: InboxNotification): Promise<void> {
    void this.inbox.markRead(item.id);

    const link = safeReturnUrl(item.link);
    if (link === null) {
      return;
    }

    if (await this.workWhereItWasMade(item)) {
      await this.router.navigateByUrl(link);
    }
  }

  /** Whether the person now works where the notification was made: already, or because the server let them move. */
  private async workWhereItWasMade(item: InboxNotification): Promise<boolean> {
    const { companyId, branchId } = this.context.selection();

    let result: ContextChangeResult;
    if (item.companyId !== companyId) {
      result = await this.context.apply({ companyId: item.companyId, branchId: item.branchId });
    } else if (item.branchId !== null && item.branchId !== branchId) {
      result = await this.context.select('branch', item.branchId);
    } else {
      return true;
    }

    if (!result.ok) {
      this.notifications.error(result.error.message);
      return false;
    }

    await this.drawn();
    return true;
  }

  /** Resolves once the page has been drawn after the change, which is when the coordinator has reacted to it. */
  private drawn(): Promise<void> {
    return new Promise((resolve) => afterNextRender(() => resolve(), { injector: this.injector }));
  }
}
