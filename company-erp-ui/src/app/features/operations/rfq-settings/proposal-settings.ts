import { Component, ElementRef, computed, effect, inject, input, signal, untracked } from '@angular/core';
import { toSignal } from '@angular/core/rxjs-interop';
import { FormControl, FormGroup, ReactiveFormsModule, type ValidationErrors, type ValidatorFn } from '@angular/forms';
import { ApiError } from '@erp/core';
import {
  Alert,
  Button,
  CancelButton,
  Card,
  Disclosure,
  FormActions,
  FormGrid,
  FormSpan,
  NotificationService,
  TextInput,
  Textarea,
  applyServerErrors,
  focusFirstInvalid,
  provideValidationMessages,
} from '@erp/ui';
import { map, startWith } from 'rxjs';
import { PROPOSAL_MESSAGES, vatPercentage } from '../proposals/proposal-decisions';
import { MAX_PROPOSAL_BODY, MAX_PROPOSAL_SUBJECT, parseVat } from '../proposals/proposal-models';
import type { ProposalSettings, ProposalSettingsInput } from './rfq-settings-api';

const NUMBER = '{number}';

const holdsNumber: ValidatorFn = (control): ValidationErrors | null => {
  const subject = String(control.value ?? '').trim();
  return subject === '' || subject.toLowerCase().includes(NUMBER) ? null : { proposalNumber: true };
};

/**
 * What a new proposal starts with (docs/adr/0071): the VAT, and the words of the mail it goes to the customer with. All of it can be changed on the proposal. They are words, so they are saved with a button
 * of their own. The page keeps the settings and saves them one after another (`persist`); what the person has typed stays when the settings are read again.
 */
@Component({
  selector: 'erp-proposal-settings',
  imports: [ReactiveFormsModule, Alert, Button, CancelButton, Card, Disclosure, FormActions, FormGrid, FormSpan, TextInput, Textarea],
  providers: [provideValidationMessages({ ...PROPOSAL_MESSAGES, proposalNumber: () => `The subject must contain ${NUMBER}, where the proposal number goes.` })],
  template: `
    <form novalidate [formGroup]="form" (ngSubmit)="save()">
      <erp-card heading="Proposals" subheading="What a proposal to a customer starts with. It can still be changed on the proposal before it is sent.">
        @if (failure(); as message) {
          <erp-alert tone="danger" heading="The settings of proposals were not saved">{{ message }}</erp-alert>
        }
        <erp-form-grid>
          <erp-text-input label="VAT (%)" formControlName="vatPercent" inputmode="decimal" autocomplete="off" [readonly]="!canEdit()" hint="Leave it empty for proposals without a VAT line." />
          <erp-text-input
            erpFormSpan="full"
            label="Subject of the mail"
            formControlName="subject"
            autocomplete="off"
            [maxlength]="subjectMax"
            [placeholder]="saved().defaultSubject"
            [readonly]="!canEdit()"
            [hint]="subjectHint"
          />
          <erp-textarea
            erpFormSpan="full"
            label="Message of the mail"
            formControlName="body"
            [rows]="9"
            [maxlength]="bodyMax"
            counter
            [placeholder]="saved().defaultBody"
            [readonly]="!canEdit()"
            [hint]="wordsHint"
          />
        </erp-form-grid>

        <erp-disclosure label="The standard text of the mail to customers">
          <div class="standard">
            <p class="label">Subject</p>
            <p class="text">{{ saved().defaultSubject }}</p>
            <p class="label">Message</p>
            <p class="text">{{ saved().defaultBody }}</p>
          </div>
        </erp-disclosure>

        @if (canEdit()) {
          <div class="footer">
            <p class="status" role="status">{{ dirty() ? 'You have changes that are not saved yet.' : '' }}</p>
            <erp-form-actions>
              <erp-cancel-button [disabled]="saving() || !dirty()" (action)="fill(saved())">Discard changes</erp-cancel-button>
              <erp-button type="submit" icon="save" [loading]="saving()" [disabled]="saving() || !dirty()">Save proposal settings</erp-button>
            </erp-form-actions>
          </div>
        }
      </erp-card>
    </form>
  `,
  styles: `
    :host {
      display: block;
      min-inline-size: 0;
    }

    .standard {
      display: grid;
      gap: var(--erp-space-1);
    }

    .label,
    .text,
    .status {
      margin: 0;
    }

    .label,
    .status {
      color: var(--erp-color-text-muted);
      font-size: var(--erp-font-size-sm);
    }

    .text {
      overflow-wrap: anywhere;
      white-space: pre-line;
    }

    .footer {
      display: flex;
      flex-wrap: wrap;
      align-items: center;
      justify-content: space-between;
      gap: var(--erp-space-3);
      margin-block-start: var(--erp-space-4);
    }
  `,
})
export class ProposalSettingsCard {
  private readonly host = inject<ElementRef<HTMLElement>>(ElementRef);
  private readonly notifications = inject(NotificationService);

  readonly saved = input.required<ProposalSettings>();
  readonly canEdit = input(false);
  /** Saves them and gives back what is saved then; null when somebody else saved the settings meanwhile, which the page has said. */
  readonly persist = input.required<(settings: ProposalSettingsInput) => Promise<ProposalSettings | null>>();

  protected readonly subjectHint = `Must contain ${NUMBER}, where the proposal number goes: the customer's reply is found by it. Leave it empty to use the standard subject.`;
  protected readonly subjectMax = MAX_PROPOSAL_SUBJECT;
  protected readonly bodyMax = MAX_PROPOSAL_BODY;
  protected readonly wordsHint =
    "Both may contain {number}, {yourRfq}, {contact} and {company}: the proposal number, the customer's own RFQ number, the person it is for and your company. Leave it empty to use the standard message.";

  protected readonly form = new FormGroup({
    vatPercent: new FormControl('', { nonNullable: true, validators: [vatPercentage] }),
    subject: new FormControl('', { nonNullable: true, validators: [holdsNumber] }),
    body: new FormControl('', { nonNullable: true }),
  });
  private readonly typed = toSignal(this.form.valueChanges.pipe(map(() => this.form.getRawValue()), startWith(this.form.getRawValue())), { requireSync: true });
  private readonly baseline = signal(this.form.getRawValue());

  protected readonly saving = signal(false);
  protected readonly failure = signal<string | null>(null);
  /** Something is typed and not saved. The page asks before it is left. */
  readonly dirty = computed(() => JSON.stringify(this.typed()) !== JSON.stringify(this.baseline()));

  constructor() {
    // What is saved is shown, unless the person has typed something else.
    effect(() => {
      const saved = this.saved();
      untracked(() => {
        if (!this.dirty()) {
          this.fill(saved);
        }
      });
    });
  }

  protected fill({ vatPercent, subject, body }: ProposalSettings): void {
    const value = { vatPercent: vatPercent === null ? '' : String(vatPercent), subject: subject ?? '', body: body ?? '' };
    this.form.reset(value);
    this.baseline.set(value);
    this.failure.set(null);
  }

  protected async save(): Promise<void> {
    if (!this.canEdit() || !this.dirty() || this.saving()) {
      return;
    }
    this.form.markAllAsTouched();
    if (this.form.invalid) {
      focusFirstInvalid(this.host.nativeElement);
      return;
    }

    this.saving.set(true);
    this.failure.set(null);
    const { vatPercent, subject, body } = this.form.getRawValue();
    try {
      const saved = await this.persist()({ vatPercent: parseVat(vatPercent), subject: subject.trim() || null, body: body.trim() || null });
      if (saved !== null) {
        this.fill(saved);
        this.notifications.success('The settings of proposals are saved.');
      }
    } catch (error) {
      const refused = ApiError.from(error);
      const about = Object.fromEntries(Object.entries(refused.fieldErrors).map(([name, words]) => [name.replace(/^.*\./, ''), words]));
      const unplaced = applyServerErrors(this.form, about);
      this.failure.set(Object.keys(about).length === 0 ? refused.message : unplaced.length > 0 ? unplaced.join(' ') : 'Nothing was saved. Look at what is marked below.');
    } finally {
      this.saving.set(false);
    }
  }
}
