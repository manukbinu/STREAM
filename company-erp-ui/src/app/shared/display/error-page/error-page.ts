import { Component, computed, inject, input } from '@angular/core';
import type { IconName } from '../../components/icon/icons';
import { UI_TEXT } from '../../ui-text';
import { EmptyState } from '../empty-state/empty-state';
import { Page } from '../page/page';

/** `not-found` is a page that does not exist, `forbidden` one the person may not open, `error` a failure, `offline` no connection. */
export type ErrorPageKind = 'not-found' | 'forbidden' | 'error' | 'offline';

const ICON: Record<ErrorPageKind, IconName> = {
  'not-found': 'file-question',
  forbidden: 'ban',
  error: 'triangle-alert',
  offline: 'wifi-off',
};

/**
 * The page for something that went wrong, by kind: a title, a sentence and an icon each (all of them overridable), the way out in the
 * `erpErrorPageActions` slot, and a reference for support when the failure has one.
 *
 * Where the way out leads (home, sign in, a retry) is the application's business, so the actions are its own:
 *
 * ```html
 * <erp-error-page kind="not-found">
 *   <erp-button erpErrorPageActions variant="primary" (action)="goToStart()">Go to the start</erp-button>
 * </erp-error-page>
 * ```
 *
 * It is a whole page: its heading is the page's `<h1>`.
 */
@Component({
  selector: 'erp-error-page',
  imports: [EmptyState, Page],
  templateUrl: './error-page.html',
  styleUrl: './error-page.scss',
})
export class ErrorPage {
  protected readonly text = inject(UI_TEXT);

  readonly kind = input<ErrorPageKind>('error');
  /** Replaces the title of the kind. */
  readonly heading = input<string | undefined>(undefined);
  /** Replaces the sentence of the kind. */
  readonly description = input<string | undefined>(undefined);
  /** The number that lets support find this failure in the logs. Shown small, in a fixed-width face, so it can be read out and copied. */
  readonly correlationId = input<string | undefined>(undefined);

  protected readonly icon = computed(() => ICON[this.kind()]);
  protected readonly title = computed(() => this.heading() ?? this.words().title);
  protected readonly sentence = computed(() => this.description() ?? this.words().description);

  private readonly words = computed(() => {
    const { text } = this;
    switch (this.kind()) {
      case 'not-found':
        return { title: text.notFoundTitle, description: text.notFoundDescription };
      case 'forbidden':
        return { title: text.forbiddenTitle, description: text.forbiddenDescription };
      case 'offline':
        return { title: text.offlineTitle, description: text.offlineDescription };
      default:
        return { title: text.errorTitle, description: text.errorDescription };
    }
  });
}
