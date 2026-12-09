import { Component, inject, signal } from '@angular/core';
import { AppearanceSync } from '@erp/layout';
import { Alert, CancelButton, ConfirmService, NotificationService, ResetButton, SaveButton } from '@erp/ui';

/**
 * The footer of every appearance screen (Theme, Typography, and the others that follow): the screen changes the interface live as a
 * preview, and this is how the person keeps it, throws it away, or goes back to the defaults. What is "kept" is what the server holds
 * for the person, so it follows them to any device. All the appearance screens share one preview and so one footer.
 */
@Component({
  selector: 'erp-appearance-actions',
  imports: [Alert, CancelButton, ResetButton, SaveButton],
  templateUrl: './appearance-actions.html',
  styleUrl: './appearance-actions.scss',
})
export class AppearanceActions {
  private readonly confirm = inject(ConfirmService);
  private readonly notifications = inject(NotificationService);
  protected readonly sync = inject(AppearanceSync);

  protected readonly busy = signal(false);
  protected readonly saving = signal(false);
  protected readonly failure = signal<string | null>(null);

  protected async save(): Promise<void> {
    this.failure.set(null);
    this.busy.set(true);
    this.saving.set(true);
    const result = await this.sync.save();
    this.saving.set(false);
    this.busy.set(false);

    if (result.ok) {
      this.notifications.success('Your appearance settings were saved.');
    } else {
      this.failure.set(result.error.message);
    }
  }

  protected revert(): void {
    this.failure.set(null);
    this.sync.revert();
  }

  protected async resetToDefaults(): Promise<void> {
    const sure = await this.confirm.ask({
      title: 'Go back to the defaults?',
      message: 'Your theme, brand colour and text size are cleared on every device you sign in on.',
      confirmLabel: 'Reset to defaults',
      tone: 'danger',
    });
    if (!sure) {
      return;
    }

    this.failure.set(null);
    this.busy.set(true);
    const result = await this.sync.resetToDefaults();
    this.busy.set(false);

    if (result.ok) {
      this.notifications.success('Your appearance settings were reset.');
    } else {
      this.failure.set(result.error.message);
    }
  }
}
