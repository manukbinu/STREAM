import { inject, signal } from '@angular/core';
import { ApiError } from '@erp/core';
import { ConfirmService, NotificationService } from '@erp/ui';
import { firstValueFrom, type Observable } from 'rxjs';
import type { LifecycleActionId } from './lifecycle';

/** What a screen has to be able to do with the API for the life cycle: `LifecycleApi` has it. */
export interface LifecycleCalls {
  run(action: LifecycleActionId, id: number, reason?: string): Observable<unknown>;
}

export interface LifecycleCommandsOptions {
  readonly api: LifecycleCalls;
  /** What the records are called in a sentence. */
  readonly noun: 'year' | 'period';
  /** A status has changed: what has to hear of it (the list loads again, the header's chip shows the new status). */
  readonly changed: () => void;
  /** The screen turned out to be out of date (the record was changed or removed by someone else): the list loads again, and nothing else does. */
  readonly stale?: () => void;
}

/** What came of an action: done (with what the server answered, if it said anything), or not done and why has been said. */
export type LifecycleOutcome = { readonly ok: true; readonly record: unknown } | { readonly ok: false };

/** Words for the sentence each action says as a question, and as it is done. */
interface Words {
  readonly title: string;
  readonly message: string;
  readonly confirmLabel: string;
  readonly done: string;
  /** For a question that asks which way is safe, such as locking, which is harder to undo than the rest. */
  readonly tone?: 'default' | 'danger';
}

function wordsFor(action: LifecycleActionId, noun: 'year' | 'period', name: string): Words {
  const year = noun === 'year';
  switch (action) {
    case 'open':
      return {
        title: `Open ${name}?`,
        message: year ? 'Posting will be allowed in its periods.' : `Posting will be allowed in ${name}.`,
        confirmLabel: 'Open',
        done: `${name} opened.`,
      };
    case 'close':
      return {
        title: `Close ${name}?`,
        message: year
          ? 'Every period of it has to be closed or locked first. Nothing is posted in it until it is reopened.'
          : 'Nothing can be posted in it until it is reopened.',
        confirmLabel: 'Close',
        done: `${name} closed.`,
      };
    case 'lock':
      return {
        title: `Lock ${name}?`,
        message: year
          ? 'Its periods are locked with it. Only someone who may reopen locked years can open it again.'
          : 'Only someone who may reopen locked periods can open it again.',
        confirmLabel: 'Lock',
        done: `${name} locked.`,
        // Harder to undo than the rest: the safe answer is the one with the focus.
        tone: 'danger',
      };
    case 'reopen':
      return {
        title: `Reopen ${name}?`,
        message: year
          ? 'Say why it is being reopened: the reason is kept in the activity log. Its periods stay as they are; each is reopened on its own.'
          : 'Say why it is being reopened: the reason is kept in the activity log.',
        confirmLabel: 'Reopen',
        done: `${name} reopened.`,
      };
  }
}

/**
 * Moves a financial year or period along its life cycle: asks first (opening, closing and locking are questions; reopening is asked for in words,
 * because why it was reopened is kept), does it, says so in a toast, and tells the screen so that it loads its list again and the header shows the
 * new status. A refusal is the server's own words in a toast, and nothing changes: what a year needs before it can open or close (periods that
 * cover it, periods that are closed) is the server's to say.
 *
 * The lists and the records share it, so the questions and the sentences are the same wherever the action is pressed.
 */
export class LifecycleCommands {
  private readonly confirm = inject(ConfirmService);
  private readonly notifications = inject(NotificationService);
  private readonly working = signal<number | null>(null);

  /** The record an action is working on, so that what can be pressed again can be switched off meanwhile. */
  readonly busy = this.working.asReadonly();

  constructor(private readonly options: LifecycleCommandsOptions) {}

  /** Asks, then does `action` to the record, and resolves to what came of it. `name` is what the person calls the record: "2026". */
  async run(action: LifecycleActionId, record: { readonly id: number; readonly name: string }): Promise<LifecycleOutcome> {
    const words = wordsFor(action, this.options.noun, record.name);

    let reason: string | undefined;
    if (action === 'reopen') {
      const given = await this.confirm.askReason({
        title: words.title,
        message: words.message,
        label: 'Reason',
        confirmLabel: words.confirmLabel,
        cancelLabel: 'Cancel',
        maxLength: 500,
      });
      if (given === null) {
        return { ok: false };
      }
      reason = given;
    } else if (!(await this.confirm.ask({ title: words.title, message: words.message, confirmLabel: words.confirmLabel, cancelLabel: 'Cancel', tone: words.tone ?? 'default' }))) {
      return { ok: false };
    }

    this.working.set(record.id);
    try {
      const answer = await firstValueFrom(this.options.api.run(action, record.id, reason), { defaultValue: null });
      this.notifications.success(words.done);
      this.options.changed();
      return { ok: true, record: answer };
    } catch (error) {
      const failure = ApiError.from(error);
      this.notifications.error(failure.message);
      if (failure.code === 'conflict.stale_record' || failure.status === 404) {
        this.options.stale?.();
      }
      return { ok: false };
    } finally {
      this.working.set(null);
    }
  }
}

/** Makes the commands of a screen (a field initialiser or a constructor, like `inject()`). */
export function injectLifecycleCommands(options: LifecycleCommandsOptions): LifecycleCommands {
  return new LifecycleCommands(options);
}
