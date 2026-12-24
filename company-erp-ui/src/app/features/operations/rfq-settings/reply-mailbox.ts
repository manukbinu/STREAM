import { Component, computed, inject, input, signal } from '@angular/core';
import { ApiError } from '@erp/core';
import { Alert, Button, NotificationService, Skeleton } from '@erp/ui';
import { firstValueFrom, type Observable } from 'rxjs';
import { moment } from '../supplier-quotations/quotation-models';
import { RfqSettingsApi, type ReplyMailbox } from './rfq-settings-api';

/**
 * How the reading of the mailbox stands that suppliers answer to: which one it is, when it was last read, what is wrong when it cannot be, and how many mails could not be put on a quotation.
 * "Check now" has it read at once instead of in a few minutes. The mailbox is the organization's, so this is the same in every company; it is changed under Administration, Settings, Mail Configuration.
 */
@Component({
  selector: 'erp-reply-mailbox',
  imports: [Alert, Button, Skeleton],
  template: `
    @if (failure(); as message) {
      <erp-alert tone="danger" heading="How the mailbox stands could not be asked">
        {{ message }}
        <erp-button size="sm" icon="refresh-cw" label="Ask again how the mailbox stands" (action)="load()">Try again</erp-button>
      </erp-alert>
    } @else if (mailbox(); as box) {
      @if (!box.isEnabled) {
        <erp-alert tone="info" heading="The mailbox is not read here">
          Another installation of the application reads it and puts the answers on its quotations. Here they are added by hand.
        </erp-alert>
      } @else {
        @if (box.problem; as problem) {
          <erp-alert tone="warning" heading="The mailbox cannot be read">
            {{ problem.message }} Until it can, answers are not put on a quotation or a proposal by themselves.{{ since() }}
          </erp-alert>
        }
        @if (box.unfiledCount > 0) {
          <erp-alert tone="warning" [heading]="unfiled()">
            {{ box.unfiledCount === 1 ? 'It may be an answer of a supplier or a customer' : 'They may be answers of suppliers or customers' }}, and could not be put on a quotation or a
            proposal.{{ lastUnfiled() }} Look in the mailbox, and add the quotation by hand where one is missing.
            @if (canEdit()) {
              <erp-button size="sm" icon="check" [loading]="busy() === 'looked'" [disabled]="busy() !== null" (action)="looked()">I have looked</erp-button>
            }
          </erp-alert>
        }
        <div class="row">
          <p class="status" role="status">{{ state() }}</p>
          @if (canEdit()) {
            <erp-button size="sm" icon="refresh-cw" [loading]="busy() === 'check'" [disabled]="busy() !== null" (action)="check()">Check now</erp-button>
          }
        </div>
      }
    } @else {
      <div aria-busy="true">
        <span class="visually-hidden">Asking how the mailbox stands</span>
        <erp-skeleton height="2.5rem" shape="block" />
      </div>
    }
  `,
  styles: `
    :host {
      display: flex;
      flex-direction: column;
      gap: var(--erp-space-3);
      min-inline-size: 0;
    }

    .row {
      display: flex;
      flex-wrap: wrap;
      align-items: center;
      justify-content: space-between;
      gap: var(--erp-space-3);
    }

    .status {
      margin: 0;
      min-inline-size: 0;
      color: var(--erp-color-text-muted);
      font-size: var(--erp-font-size-sm);
      overflow-wrap: anywhere;
    }

    .visually-hidden {
      position: absolute;
      inline-size: 1px;
      block-size: 1px;
      margin: -1px;
      padding: 0;
      overflow: hidden;
      border: 0;
      white-space: nowrap;
      clip-path: inset(50%);
    }
  `,
})
export class ReplyMailboxState {
  private readonly api = inject(RfqSettingsApi);
  private readonly notifications = inject(NotificationService);

  /** The person may change the settings: only then is there something to press. */
  readonly canEdit = input.required<boolean>();

  protected readonly mailbox = signal<ReplyMailbox | null>(null);
  protected readonly failure = signal<string | null>(null);
  /** What is being asked of the server at this moment. */
  protected readonly busy = signal<'check' | 'looked' | null>(null);

  protected readonly state = computed(() => {
    const box = this.mailbox();
    if (box === null) {
      return '';
    }

    const where = box.address === null ? 'No mailbox is set up yet.' : `Suppliers answer to ${box.address}.`;
    if (this.busy() === 'check') {
      return `${where} It is being read. This can take a minute.`;
    }

    if (box.isReading) {
      return `${where} It is being read now.`;
    }

    return box.lastReadAt === null ? (box.address === null ? where : `${where} It has not been read yet.`) : `${where} It was last read on ${moment(box.lastReadAt)}.`;
  });

  protected readonly since = computed(() => {
    const since = this.mailbox()?.problemSince;
    return since == null ? '' : ` It has been so since ${moment(since)}.`;
  });
  protected readonly unfiled = computed(() => (this.mailbox()?.unfiledCount === 1 ? '1 mail needs somebody to look' : `${this.mailbox()?.unfiledCount ?? 0} mails need somebody to look`));
  protected readonly lastUnfiled = computed(() => {
    const last = this.mailbox()?.lastUnfiledAt;
    return last == null ? '' : this.mailbox()?.unfiledCount === 1 ? ` It came on ${moment(last)}.` : ` The last one came on ${moment(last)}.`;
  });

  constructor() {
    void this.load();
  }

  protected async load(): Promise<void> {
    this.failure.set(null);
    try {
      this.mailbox.set(await firstValueFrom(this.api.mailbox()));
    } catch (error) {
      this.failure.set(ApiError.from(error).message);
    }
  }

  protected async check(): Promise<void> {
    const box = await this.ask('check', this.api.checkMailbox());
    // What is wrong stands above, in words: it needs no message of its own.
    if (box !== null && box.problem === null) {
      if (box.isReading) {
        this.notifications.info('There is much to read. It goes on by itself: look again in a few minutes.');
      } else {
        this.notifications.success('The mailbox has been read.');
      }
    }
  }

  protected async looked(): Promise<void> {
    await this.ask('looked', this.api.mailboxLooked());
  }

  private async ask(what: 'check' | 'looked', answer: Observable<ReplyMailbox>): Promise<ReplyMailbox | null> {
    if (this.busy() !== null) {
      return null;
    }

    this.busy.set(what);
    try {
      const box = await firstValueFrom(answer);
      this.mailbox.set(box);
      return box;
    } catch (error) {
      this.notifications.error(ApiError.from(error).message);
      return null;
    } finally {
      this.busy.set(null);
    }
  }
}
