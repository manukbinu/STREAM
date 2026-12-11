import { Component, computed, effect, inject, signal, untracked } from '@angular/core';
import { takeUntilDestroyed } from '@angular/core/rxjs-interop';
import { FormControl, FormGroup, ReactiveFormsModule } from '@angular/forms';
import { ApiError, WorkingContextStore } from '@erp/core';
import { Alert, Button, Card, EmptyState, NotificationService, PERMISSION_CHECKER, Page, PageHeader, Skeleton, Switch } from '@erp/ui';
import { concatMap, firstValueFrom } from 'rxjs';
import { OPERATIONS_PERMISSIONS } from '../permissions';
import { BranchSettingsApi } from './branch-settings-api';

type Status = 'loading' | 'ready' | 'error';

/**
 * Operations, Branch-wise settings: for each list, whether a branch sees only what it added or everything the company has. A toggle is
 * saved as it is pressed, so there is nothing left unsaved to lose.
 */
@Component({
  selector: 'erp-branch-settings-page',
  imports: [ReactiveFormsModule, Alert, Button, Card, EmptyState, Page, PageHeader, Skeleton, Switch],
  templateUrl: './branch-settings-page.html',
  styleUrl: './branch-settings-page.scss',
})
export class BranchSettingsPage {
  private readonly api = inject(BranchSettingsApi);
  private readonly permissions = inject(PERMISSION_CHECKER);
  private readonly notifications = inject(NotificationService);
  protected readonly context = inject(WorkingContextStore);

  protected readonly hasCompany = computed(() => this.context.selection().companyId !== null);
  protected readonly canEdit = computed(() => this.permissions.can(OPERATIONS_PERMISSIONS.branchSettings.edit));
  protected readonly status = signal<Status>('loading');
  protected readonly failure = signal('');

  protected readonly form = new FormGroup({
    customers: new FormControl(false, { nonNullable: true }),
    suppliers: new FormControl(false, { nonNullable: true }),
    paymentSchedules: new FormControl(false, { nonNullable: true }),
    termsAndConditions: new FormControl(false, { nonNullable: true }),
    documentTypes: new FormControl(false, { nonNullable: true }),
  });

  private version = 0;

  constructor() {
    // The choice belongs to a company: another company is another choice.
    effect(() => {
      const company = this.context.selection().companyId;
      untracked(() => {
        if (company !== null) {
          void this.load();
        }
      });
    });

    // One save at a time, each with the version the one before it was given.
    this.form.valueChanges.pipe(concatMap(() => this.save()), takeUntilDestroyed()).subscribe();
  }

  protected async load(): Promise<void> {
    this.status.set('loading');
    try {
      const { version, ...choice } = await firstValueFrom(this.api.get());
      this.version = version;
      this.form.setValue(choice, { emitEvent: false });
      this.status.set('ready');
    } catch (error) {
      this.failure.set(ApiError.from(error).message);
      this.status.set('error');
    }
  }

  private async save(): Promise<void> {
    try {
      const saved = await firstValueFrom(this.api.save({ ...this.form.getRawValue(), version: this.version }));
      this.version = saved.version;
      this.notifications.success('Setting saved.');
    } catch (error) {
      // What is on screen is not what is saved: say why, and show what is.
      this.notifications.error(ApiError.from(error).message);
      await this.load();
    }
  }
}
