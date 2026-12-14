import { Directive, computed, inject } from '@angular/core';
import { Router } from '@angular/router';
import { MAIL_SETTINGS_ROUTE } from '@erp/core';
import { ConfirmService, ModalRef, PERMISSION_CHECKER, UI_TEXT } from '@erp/ui';
import { OPERATIONS_PERMISSIONS } from '../permissions';

/** Where a person sets up their own mail from Operations: Settings, Mail Configuration (docs/adr/0054). */
export const MAIL_CONFIGURATION_ROUTE = '/operations/mail-configuration';

/**
 * A link to the page where a person sets up their own mail, for a screen that finds they have not (an enquiry cannot be sent as them yet). It goes to Operations, Settings,
 * Mail Configuration when the person may see that page, and to Settings, Mail, which everybody has, when not: the same page in both.
 *
 * A link inside a window is a way out of it. The window closes with its screen, so the page opens in front of the list and not behind a window; and what the person changed in
 * the window and did not save is asked about first, as closing it would ask. A click that asks for something else (a new tab, a new window) is the browser's own.
 *
 * ```html
 * <a class="note" erpMailPage>Set up your mail</a>
 * ```
 */
@Directive({
  selector: 'a[erpMailPage]',
  host: { '[attr.href]': 'target()', '(click)': 'open($event)' },
})
export class MailPageLink {
  private readonly checker = inject(PERMISSION_CHECKER);
  private readonly router = inject(Router);
  private readonly confirm = inject(ConfirmService);
  private readonly text = inject(UI_TEXT);
  /** The window the link is in, when it is in one. */
  private readonly modal = inject(ModalRef, { optional: true });

  protected readonly target = computed(() => (this.checker.can(OPERATIONS_PERMISSIONS.mailConfiguration.view) ? MAIL_CONFIGURATION_ROUTE : MAIL_SETTINGS_ROUTE));

  protected async open(event: MouseEvent): Promise<void> {
    if (event.defaultPrevented || event.button !== 0 || event.ctrlKey || event.metaKey || event.shiftKey || event.altKey) {
      return;
    }

    event.preventDefault();
    if (this.modal?.dirty()) {
      const leave = await this.confirm.ask({
        title: this.text.discardTitle,
        message: 'You have changes that are not saved. If you leave now, they are lost.',
        confirmLabel: this.text.discard,
        cancelLabel: this.text.keepEditing,
        tone: 'danger',
      });
      if (!leave) {
        return;
      }
    }

    await this.router.navigateByUrl(this.target());
  }
}
