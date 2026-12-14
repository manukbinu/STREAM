import { inject } from '@angular/core';
import type { CanDeactivateFn } from '@angular/router';
import { ConfirmService } from '@erp/ui';

/** Leaving a person's own mail settings with changes that were not saved: ask first. */
export const leaveMailConfigurationGuard: CanDeactivateFn<{ hasUnsavedChanges(): boolean }> = (screen) =>
  screen.hasUnsavedChanges()
    ? inject(ConfirmService).ask({
        title: 'Discard changes?',
        message: 'You changed this page but did not save it. If you leave now, the changes are lost.',
        confirmLabel: 'Discard',
        cancelLabel: 'Keep editing',
        tone: 'danger',
      })
    : true;
