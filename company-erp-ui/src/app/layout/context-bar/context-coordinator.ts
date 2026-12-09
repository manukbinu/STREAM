import { Service, computed, effect, inject, signal, untracked } from '@angular/core';
import { Router } from '@angular/router';
import { WorkingContextStore } from '@erp/core';
import { ModalService, NotificationService } from '@erp/ui';
import { ContextSelectionDialog, type ContextSelectionResult } from './context-selection-dialog';

/**
 * What happens around the working context that is neither the header's nor the store's business (docs/adr/0016):
 *
 *  - **Asking.** When something is missing (a first sign-in with several companies, a branch that is not remembered) or a screen asks the person
 *    to choose, the selection dialog opens. A person who answers "Not now" is not asked again for the same gap; they are asked again when the gap
 *    changes or a screen asks.
 *  - **Telling.** When the store had to change the context under the person (access removed, a company switched off), a toast says so.
 *  - **After a change.** The company, branch or financial period changed, so whatever record was open belongs to the old one: every modal closes, a
 *    `?view=` or `?edit=` link is dropped, and the change is announced to screen readers. The lists reload by themselves: they read `WorkingContextStore.key`.
 */
@Service()
export class ContextCoordinator {
  private readonly store = inject(WorkingContextStore);
  private readonly modals = inject(ModalService);
  private readonly router = inject(Router);
  private readonly notifications = inject(NotificationService);

  private dialogOpen = false;
  /** The gap the person last said "Not now" to, so the same gap does not ask again. */
  private declined: string | null = null;
  private lastKey: string | null = null;
  private seenRequests: number;

  private readonly announcementState = signal('');
  /** Said to screen readers when the company or branch changes. */
  readonly announcement = this.announcementState.asReadonly();

  private readonly gap = computed(() => (this.store.needsChoice() ? `${this.store.view().missing?.join(',') ?? ''}|${this.store.key()}` : null));

  constructor() {
    this.seenRequests = this.store.selectionRequests();

    // Asked for by a screen, or missing.
    effect(() => {
      const requests = this.store.selectionRequests();
      untracked(() => {
        if (requests !== this.seenRequests) {
          this.seenRequests = requests;
          void this.openDialog();
        }
      });
    });

    effect(() => {
      const gap = this.gap();
      untracked(() => {
        if (gap === null) {
          this.declined = null;
        } else if (gap !== this.declined) {
          void this.openDialog();
        }
      });
    });

    // Changed under the person.
    effect(() => {
      const notice = this.store.notice();
      if (notice !== null) {
        untracked(() => {
          this.notifications.warning(notice);
          this.store.dismissNotice();
        });
      }
    });

    // Changed by the person, or by the server.
    effect(() => {
      const ready = this.store.view().load === 'ready';
      const key = this.store.key();
      untracked(() => {
        if (!ready) {
          return;
        }
        if (this.lastKey !== null && this.lastKey !== key) {
          this.contextChanged();
        }
        this.lastKey = key;
      });
    });
  }

  /** Opens the dialog that asks where the person is working, unless it is open already. Resolves once it is closed. */
  async openDialog(): Promise<void> {
    if (this.dialogOpen) {
      return;
    }

    this.dialogOpen = true;
    try {
      const ref = this.modals.open<ContextSelectionDialog, ContextSelectionResult>(ContextSelectionDialog, {
        title: 'Where are you working?',
        mode: 'edit',
        size: 'sm',
        closeOnBackdrop: false,
      });
      const result = await new Promise<ContextSelectionResult>((resolve) => ref.closed.subscribe((value) => resolve(value)));
      if (result !== true && this.gap() !== null) {
        this.declined = this.gap();
      }
    } finally {
      this.dialogOpen = false;
    }
  }

  private contextChanged(): void {
    // A record that was open belongs to the old company or branch.
    this.modals.closeAll();
    void this.router.navigate([], { queryParams: { view: null, edit: null }, queryParamsHandling: 'merge', replaceUrl: true });

    const company = this.store.company();
    const where = [company?.name, this.store.branch()?.name, this.store.period()?.name].filter((name): name is string => name !== undefined);
    this.announcementState.set(company === null ? '' : `Now working in ${where.join(', ')}.`);
  }
}
