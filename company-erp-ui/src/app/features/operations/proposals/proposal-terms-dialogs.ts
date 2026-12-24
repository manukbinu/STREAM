import { Component, computed, inject, signal } from '@angular/core';
import { rxResource } from '@angular/core/rxjs-interop';
import { FormGroup, ReactiveFormsModule, Validators } from '@angular/forms';
import { ApiError } from '@erp/core';
import { requiredText } from '@erp/core/records';
import { Alert, Button, FormGrid, FormModal, FormSpan, Skeleton, TextInput, Textarea, injectModal, type FormSaveResult } from '@erp/ui';
import { filled } from '../record-parts/form-parts';
import { RecordTerms } from '../record-parts/record-terms';
import { MAX_TERMS_BODY, MAX_TERMS_TITLE, type ProposalTerms } from './proposal-models';
import { ProposalsApi } from './proposals-api';

/** What the window of one set of terms is opened with: the set to change, or null to write a new one. */
export interface ProposalTermsData {
  readonly terms: ProposalTerms | null;
}

/** One set of terms and conditions, in the words this proposal has them in. The company's own terms, where they came from, stay as they are. */
@Component({
  selector: 'erp-proposal-terms-dialog',
  imports: [ReactiveFormsModule, FormGrid, FormModal, FormSpan, TextInput, Textarea],
  template: `
    <erp-form-modal [form]="form" [save]="save" saveLabel="Put in the proposal">
      <erp-form-grid>
        <erp-text-input erpFormSpan="full" label="Title" formControlName="title" autocomplete="off" [maxlength]="maxTitle" />
        <erp-textarea erpFormSpan="full" label="Wording" formControlName="body" [rows]="10" [maxlength]="maxBody" counter hint="It stands in the proposal as you write it here. Your company's own terms are not changed." />
      </erp-form-grid>
    </erp-form-modal>
  `,
})
export class ProposalTermsDialog {
  private readonly terms = injectModal<ProposalTermsData, ProposalTerms>().data.terms;
  protected readonly maxTitle = MAX_TERMS_TITLE;
  protected readonly maxBody = MAX_TERMS_BODY;

  protected readonly form = new FormGroup({
    title: filled(this.terms?.title ?? '', requiredText, Validators.maxLength(MAX_TERMS_TITLE)),
    body: filled(this.terms?.body ?? '', requiredText, Validators.maxLength(MAX_TERMS_BODY)),
  });

  protected readonly save = ({ title, body }: ProposalTerms): Promise<FormSaveResult<ProposalTerms>> =>
    Promise.resolve({ ok: true, value: { title: title.trim(), body: body.replaceAll('\r\n', '\n').trim() } });
}

/** What the window for choosing is opened with: the titles that are in the proposal already, which are not offered again. */
export interface ProposalTermsChoiceData {
  readonly held: readonly string[];
}

/** The company's own terms and conditions for customers, to put some of them in the proposal: ticked, and copied as they are now. */
@Component({
  selector: 'erp-proposal-terms-choice',
  imports: [Alert, Button, FormModal, RecordTerms, Skeleton],
  template: `
    <erp-form-modal [form]="form" [save]="save" saveLabel="Put in the proposal">
      @if (failure(); as why) {
        <erp-alert tone="danger" heading="The terms and conditions could not be read">
          <p class="why">{{ why }}</p>
          <erp-button size="sm" icon="refresh-cw" (action)="own.reload()">Try again</erp-button>
        </erp-alert>
      } @else if (own.isLoading()) {
        <div aria-busy="true">
          <span class="visually-hidden">Loading the terms and conditions</span>
          <erp-skeleton shape="block" height="8rem" />
        </div>
      } @else {
        <erp-record-terms
          [offered]="offered()"
          [chosen]="chosen()"
          (chosenChange)="choose($event)"
          [editable]="true"
          emptyTitle="Nothing to add"
          emptyDescription="Your company has no other terms and conditions for customers. They are kept in Operations > Basic > Terms and Conditions."
        />
      }
    </erp-form-modal>
  `,
  styles: `
    .why {
      margin: 0 0 var(--erp-space-3);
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
export class ProposalTermsChoice {
  private readonly api = inject(ProposalsApi);
  private readonly held = new Set(injectModal<ProposalTermsChoiceData, readonly ProposalTerms[]>().data.held);

  protected readonly form = new FormGroup({ chosen: filled<readonly number[]>([]) });
  protected readonly chosen = signal<readonly number[]>([]);
  protected readonly own = rxResource({ stream: () => this.api.terms() });
  protected readonly offered = computed(() => (this.own.hasValue() ? this.own.value() : []).filter((terms) => !this.held.has(terms.title)));
  protected readonly failure = computed(() => {
    const error = this.own.error();
    return error === undefined ? null : ApiError.from(error).message;
  });

  protected choose(ids: readonly number[]): void {
    this.chosen.set(ids);
    this.form.controls.chosen.setValue(ids);
    this.form.controls.chosen.markAsDirty();
  }

  /** In the order they were ticked: the order they get in the proposal, where they can be moved. */
  protected readonly save = (): Promise<FormSaveResult<readonly ProposalTerms[]>> => {
    const offered = this.offered();
    return Promise.resolve({ ok: true, value: this.chosen().flatMap((id) => offered.filter((terms) => terms.id === id).map(({ title, body }) => ({ title, body }))) });
  };
}
