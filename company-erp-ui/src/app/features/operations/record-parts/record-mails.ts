import { NgTemplateOutlet } from '@angular/common';
import { Component, computed, input, output, signal, type TemplateRef } from '@angular/core';
import { Alert, Button, Card, EmptyState, StatusBadge, formatBytes } from '@erp/ui';
import { moment, versionName } from '../supplier-quotations/quotation-models';

/** A file that came with a mail, as far as the mail shows it. */
export interface MailedFile {
  readonly id: number;
  readonly fileName: string;
  readonly sizeBytes: number;
}

/** One mail of a record that is in versions, as plain text. */
export interface RecordMail<TFile extends MailedFile> {
  readonly id: number;
  readonly versionNumber: number;
  readonly direction: 'received' | 'sent';
  readonly at: string;
  readonly senderName: string | null;
  readonly senderAddress: string | null;
  readonly subject: string;
  readonly text: string;
  readonly textIsCut: boolean;
  /** It came from an address nobody knows as theirs. */
  readonly senderIsUnknown: boolean;
  /** The mail service could not confirm that it is from the address it names. */
  readonly senderCheckFailed: boolean;
  readonly notes: readonly { readonly message: string }[];
  readonly files: readonly TFile[];
}

/** Who the mails are exchanged with. */
export type Correspondent = 'supplier' | 'customer';

interface Words {
  readonly unknown: string;
  readonly unconfirmed: string;
  readonly none: string;
}

const WORDS: Readonly<Record<Correspondent, Words>> = {
  supplier: {
    unknown: 'This came from an address you did not write to. Make sure it is from the supplier before you rely on it.',
    unconfirmed: 'The mail service could not check that this mail is from the address it names. Ask the supplier in another way before you act on it.',
    none: 'What the supplier writes, and what it is sent from here, is kept in this tab.',
  },
  customer: {
    unknown: 'This came from an address that is not on record for the customer. Make sure it is from them before you rely on it.',
    unconfirmed: 'The mail service could not check that this mail is from the address it names. Ask the customer in another way before you act on it.',
    none: 'What the customer writes about this proposal, and what they are sent from here, is kept in this tab.',
  },
};

/** A mail longer than this is shown by its beginning until the person asks for the rest: an answer often drags the whole conversation behind it. */
const SHOWN_AT_FIRST = 1500;

interface Shown<TFile extends MailedFile> extends RecordMail<TFile> {
  readonly about: string;
  readonly direct: { readonly label: string; readonly tone: 'info' | 'neutral' };
  readonly beginning: string;
  readonly isLong: boolean;
}

/**
 * The mails that were exchanged about a record, the newest first: what the other side wrote and what it was sent, as plain text and never as a page (nothing in a mail is run, fetched or followed).
 * What makes a mail doubtful is said on it: an address nobody knows, or a sender the mail service could not confirm. The address a mail came from is shown here and nowhere else.
 *
 * What else can be done with a file of a mail, besides downloading it, is the template a window gives (`fileActions`, with the file as `let-file`).
 */
@Component({
  selector: 'erp-record-mails',
  imports: [Alert, Button, Card, EmptyState, NgTemplateOutlet, StatusBadge],
  template: `
    @for (mail of shown(); track mail.id) {
      <erp-card variant="flat" [headingLevel]="3" [heading]="mail.subject || 'No subject'" [subheading]="mail.about">
        <span erpCardActions class="badges">
          <erp-status-badge [tone]="mail.direct.tone" [label]="mail.direct.label" />
          <erp-status-badge tone="neutral" [label]="name(mail.versionNumber)" />
        </span>

        <div class="body">
          @if (mail.senderIsUnknown) {
            <erp-alert tone="warning">{{ words().unknown }}</erp-alert>
          }
          @if (mail.senderCheckFailed) {
            <erp-alert tone="warning" heading="The sender could not be confirmed">{{ words().unconfirmed }}</erp-alert>
          }

          @if (mail.text) {
            <p class="text">{{ mail.isLong && !opened().has(mail.id) ? mail.beginning : mail.text }}</p>
          } @else {
            <p class="note">There is no text in this mail.</p>
          }
          @if (mail.isLong) {
            <erp-button class="more" size="sm" variant="ghost" [label]="(opened().has(mail.id) ? 'Show less of ' : 'Show the whole text of ') + (mail.subject || 'this mail')" (action)="toggle(mail.id)">
              {{ opened().has(mail.id) ? 'Show less' : 'Show the whole text' }}
            </erp-button>
          }
          @if (mail.textIsCut) {
            <p class="note">The mail was longer than what is kept. Open it in the mailbox to read the rest.</p>
          }

          @if (mail.notes.length > 0) {
            <ul class="notes">
              @for (note of mail.notes; track $index) {
                <li>{{ note.message }}</li>
              }
            </ul>
          }

          @if (mail.files.length > 0) {
            <ul class="files" role="list" [attr.aria-label]="'Files of ' + (mail.subject || 'this mail')">
              @for (file of mail.files; track file.id) {
                <li class="file">
                  <erp-button size="sm" variant="ghost" icon="download" truncate [label]="'Download ' + file.fileName" (action)="download.emit(file)">{{ file.fileName }}</erp-button>
                  <span class="note">{{ size(file.sizeBytes) }}</span>
                  <ng-container [ngTemplateOutlet]="fileActions()" [ngTemplateOutletContext]="{ $implicit: file }" />
                </li>
              }
            </ul>
          }
        </div>
      </erp-card>
    } @empty {
      <erp-empty-state icon="mail" heading="No mails yet" [description]="words().none" />
    }
  `,
  styles: `
    :host {
      display: grid;
      /* No wider than the window, whatever is in a mail. */
      grid-template-columns: minmax(0, 1fr);
      gap: var(--erp-space-4);
      min-inline-size: 0;
    }

    .badges {
      display: flex;
      flex-wrap: wrap;
      gap: var(--erp-space-2);
    }

    .body {
      display: grid;
      gap: var(--erp-space-3);
      justify-items: start;
      min-inline-size: 0;
    }

    .text {
      margin: 0;
      max-inline-size: 100%;
      white-space: pre-wrap;
      overflow-wrap: anywhere;
    }

    .note {
      margin: 0;
      color: var(--erp-color-text-muted);
      font-size: var(--erp-font-size-sm);
    }

    .notes {
      margin: 0;
      padding-inline-start: var(--erp-space-4);
      font-size: var(--erp-font-size-sm);
    }

    .files {
      display: grid;
      gap: var(--erp-space-2);
      margin: 0;
      padding: 0;
      list-style: none;
      max-inline-size: 100%;
    }

    .file {
      display: flex;
      flex-wrap: wrap;
      align-items: center;
      gap: var(--erp-space-2);
      min-inline-size: 0;
    }
  `,
})
export class RecordMails<TFile extends MailedFile> {
  readonly with = input.required<Correspondent>();
  /** The mails, oldest first, as the server gives them. */
  readonly mails = input.required<readonly RecordMail<TFile>[]>();
  /** What can be done with a file besides downloading it. */
  readonly fileActions = input<TemplateRef<{ readonly $implicit: TFile }> | null>(null);

  readonly download = output<TFile>();

  protected readonly name = versionName;
  protected readonly size = formatBytes;
  protected readonly words = computed(() => WORDS[this.with()]);
  /** The long mails whose whole text is shown. */
  protected readonly opened = signal<ReadonlySet<number>>(new Set());

  protected readonly shown = computed<readonly Shown<TFile>[]>(() =>
    [...this.mails()].reverse().map((mail) => {
      const received = mail.direction === 'received';
      const sender = mail.senderName !== null && mail.senderAddress !== null ? `${mail.senderName} (${mail.senderAddress})` : (mail.senderName ?? mail.senderAddress);
      return {
        ...mail,
        about: `${moment(mail.at)}${sender === null ? '' : `, ${received ? 'from' : 'by'} ${sender}`}`,
        direct: received ? { label: 'Received', tone: 'info' } : { label: 'Sent', tone: 'neutral' },
        beginning: `${mail.text.slice(0, SHOWN_AT_FIRST).trimEnd()}…`,
        isLong: mail.text.length > SHOWN_AT_FIRST,
      };
    }),
  );

  protected toggle(id: number): void {
    this.opened.update((ids) => {
      const next = new Set(ids);
      if (!next.delete(id)) {
        next.add(id);
      }
      return next;
    });
  }
}
