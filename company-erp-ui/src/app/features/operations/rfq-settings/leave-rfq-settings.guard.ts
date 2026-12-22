import { inject } from '@angular/core';
import type { CanDeactivateFn } from '@angular/router';
import { ConfirmService } from '@erp/ui';

/** Leaving the RFQ settings with something that was not saved (the words of the enquiry, or the roles that are told): ask first. */
export const leaveRfqSettingsGuard: CanDeactivateFn<{ hasUnsavedChanges(): boolean }> = (screen) =>
  screen.hasUnsavedChanges()
    ? inject(ConfirmService).ask({
        title: 'Discard changes?',
        message: 'You changed these settings but did not save everything. If you leave now, what is not saved is lost.',
        confirmLabel: 'Discard',
        cancelLabel: 'Keep editing',
        tone: 'danger',
      })
    : true;
