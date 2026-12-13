import { inject } from '@angular/core';
import type { CanDeactivateFn } from '@angular/router';
import { ConfirmService } from '@erp/ui';

/** Leaving the RFQ settings with words for the enquiry that were not saved: ask first. */
export const leaveRfqSettingsGuard: CanDeactivateFn<{ hasUnsavedChanges(): boolean }> = (screen) =>
  screen.hasUnsavedChanges()
    ? inject(ConfirmService).ask({
        title: 'Discard changes?',
        message: 'You changed the text of the email to suppliers but did not save it. If you leave now, the changes are lost.',
        confirmLabel: 'Discard',
        cancelLabel: 'Keep editing',
        tone: 'danger',
      })
    : true;
