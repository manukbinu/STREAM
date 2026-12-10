import { inject } from '@angular/core';
import type { CanDeactivateFn } from '@angular/router';
import { ConfirmService } from '@erp/ui';

/** A screen that knows whether it holds changes that were not saved. */
export interface HasUnsavedChanges {
  hasUnsavedChanges(): boolean;
}

/**
 * Leaving a screen of the Settings module that has changes that were not saved: ask first, and stay where the person is if they would rather keep
 * editing. (The appearance screens have a guard of their own, `unsavedAppearanceGuard`, because what they hold is a preview on the whole application.)
 */
export const unsavedChangesGuard: CanDeactivateFn<HasUnsavedChanges> = async (screen) => {
  if (!screen.hasUnsavedChanges()) {
    return true;
  }

  return inject(ConfirmService).ask({
    title: 'Discard changes?',
    message: 'You changed this page but did not save it. If you leave now, the changes are lost.',
    confirmLabel: 'Discard',
    cancelLabel: 'Keep editing',
    tone: 'danger',
  });
};
