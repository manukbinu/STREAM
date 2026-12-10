import { Component, computed, inject, input, signal } from '@angular/core';
import type { PreferenceKey } from '@erp/core';
import { AppearanceSync } from '@erp/layout';
import { ThemeService } from '@erp/theme';
import { Alert, CancelButton, ConfirmService, NotificationService, ResetButton, SaveButton } from '@erp/ui';

/**
 * The footer of every appearance screen (Typography, Theme, Navbar, Sidebar, Layout): the screen changes the interface live as a preview, and this is
 * how the person keeps it, throws it away, or goes back to the defaults. What is "kept" is what the server holds for the person, so it follows them to
 * any device. All the appearance screens share one preview and so one footer.
 *
 *  - **Save** keeps what is on screen, when its colours can be read. What the person did not change stays what the organization says.
 *  - **Discard changes** puts the preview back to what is saved.
 *  - **Reset to defaults** forgets the person's own choices for the settings of this screen only (`keys`), after asking, and always works: whatever is
 *    on screen, whatever colours it holds, it goes back to what the organization says, or to the application's own.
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
  private readonly theme = inject(ThemeService);
  protected readonly sync = inject(AppearanceSync);

  /** The settings of the screen: what Reset forgets. */
  readonly keys = input.required<readonly PreferenceKey[]>();
  /** What the screen's settings are called in a sentence: "Your typography settings were reset." */
  readonly noun = input('appearance');

  protected readonly busy = signal(false);
  protected readonly saving = signal(false);
  protected readonly failure = signal<string | null>(null);

  /** Everything on the screen is the organization's: there is nothing of the person's own to keep, change or forget. */
  protected readonly allLocked = computed(() => this.keys().every((key) => this.sync.isLocked(key)));
  protected readonly canSave = computed(() => this.sync.hasUnsavedChanges() && this.theme.canSave());
  protected readonly status = computed(() => {
    if (this.allLocked()) {
      return 'Everything on this page is set by your organization.';
    }
    if (!this.sync.hasUnsavedChanges()) {
      return 'Everything you see here is saved to your account.';
    }
    return this.theme.canSave() ? 'You have changes that are not saved yet.' : 'Some colours cannot be read, so they are not on the page, and these changes cannot be saved yet.';
  });

  protected async save(): Promise<void> {
    this.failure.set(null);
    this.busy.set(true);
    this.saving.set(true);
    const result = await this.sync.save();
    this.saving.set(false);
    this.busy.set(false);

    if (result.ok) {
      this.notifications.success(`Your ${this.noun()} settings were saved.`);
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
      message: `Your own ${this.noun()} choices are cleared on every device you sign in on. What your organization has set applies instead, or else the application's own.`,
      confirmLabel: 'Reset to defaults',
      tone: 'danger',
    });
    if (!sure) {
      return;
    }

    this.failure.set(null);
    this.busy.set(true);
    const result = await this.sync.reset(this.keys());
    this.busy.set(false);

    if (result.ok) {
      this.notifications.success(`Your ${this.noun()} settings were reset.`);
    } else {
      this.failure.set(result.error.message);
    }
  }
}
