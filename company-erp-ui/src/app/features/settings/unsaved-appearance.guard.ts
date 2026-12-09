import { inject } from '@angular/core';
import type { CanDeactivateFn } from '@angular/router';
import { AppearanceSync } from '@erp/layout';
import { ConfirmService } from '@erp/ui';

/**
 * Leaving an appearance screen with a preview that was not kept: ask first. If the person lets it go, the preview is thrown away, so
 * the rest of the application does not quietly carry on looking like something that was never saved.
 */
export const unsavedAppearanceGuard: CanDeactivateFn<unknown> = async () => {
  const sync = inject(AppearanceSync);
  if (!sync.hasUnsavedChanges()) {
    return true;
  }

  const leave = await inject(ConfirmService).ask({
    title: 'Discard changes?',
    message: 'You changed how the application looks but did not save it. If you leave now, it goes back to what you had.',
    confirmLabel: 'Discard',
    cancelLabel: 'Keep editing',
    tone: 'danger',
  });

  if (leave) {
    sync.revert();
  }
  return leave;
};
