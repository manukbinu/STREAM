import { computed, signal } from '@angular/core';
import { toSignal } from '@angular/core/rxjs-interop';
import { FormGroup, Validators, type ValidationErrors, type ValidatorFn } from '@angular/forms';
import { textOrNull, trimmed } from '@erp/core/records';
import type { ValidationMessages } from '@erp/ui';
import { filled } from '../record-parts/form-parts';
import type { Decisions } from '../record-parts/live-figures';
import {
  MAX_CONTACT_NAME,
  MAX_COPIES,
  MAX_PROPOSAL_BODY,
  MAX_PROPOSAL_SUBJECT,
  MAX_TERMS_LINE,
  MAX_VALIDITY_DAYS,
  MAX_VAT_PERCENT,
  addressesOf,
  parseValidity,
  parseVat,
  type ProposalField,
  type ProposalFigures,
  type ProposalInput,
  type ProposalItem,
  type ProposalTerms,
  type ProposalVersion,
  type ProposalWording,
  type ProposalWords,
} from './proposal-models';

const isEmpty = (value: unknown): boolean => String(value ?? '').trim() === '';

const validity: ValidatorFn = (control): ValidationErrors | null => (isEmpty(control.value) || parseValidity(String(control.value)) !== null ? null : { validity: true });

export const vatPercentage: ValidatorFn = (control): ValidationErrors | null => (isEmpty(control.value) || parseVat(String(control.value)) !== null ? null : { vat: true });

/** Every address in the field has to be one; which is not is said, because it stands among others. */
const copies: ValidatorFn = (control): ValidationErrors | null => {
  const addresses = addressesOf(String(control.value ?? ''));
  const wrong = addresses.find((address) => Validators.email({ value: address } as never) !== null);
  return wrong !== undefined ? { address: wrong } : addresses.length > MAX_COPIES ? { copies: true } : null;
};

/** The words for what can be wrong with what is typed in a proposal. */
export const PROPOSAL_MESSAGES: ValidationMessages = {
  validity: () => `Enter a number of days from 1 to ${MAX_VALIDITY_DAYS}, or nothing.`,
  vat: () => `Enter a percentage from 0 to ${MAX_VAT_PERCENT}, such as 5, or nothing for no VAT line.`,
  address: (error) => `"${String(error)}" is not an email address.`,
  copies: () => `A copy can go to at most ${MAX_COPIES} addresses.`,
};

/** The tabs a person fills in, in their order. */
export type ProposalPart = 'items' | 'terms' | 'message';

/** Which fields stand on which tab. */
const PARTS = {
  items: ['vatPercent', 'words'],
  terms: ['contactName', 'validityDays', 'paymentTerms', 'deliveryTerms', 'terms'],
  message: ['recipient', 'cc', 'subject', 'body'],
} as const;

/** What an item can be put in words of its own in, and what the server calls each. */
const FIELDS: readonly { readonly name: keyof ProposalWording; readonly field: ProposalField }[] = [
  { name: 'description', field: 'description' },
  { name: 'specification', field: 'specification' },
  { name: 'manufacturer', field: 'manufacturer' },
  { name: 'partNumber', field: 'part_number' },
  { name: 'deliveryDays', field: 'delivery_days' },
];

const written = (value: string | number | null): string | null => (value === null ? null : String(value));

/** The words of its own that an item needs to read like this: one for every field that says something else than what stands there by itself. */
export function wordsFor(item: ProposalItem, reading: ProposalWording): readonly ProposalWords[] {
  const { key, offered } = item;
  return offered === null
    ? []
    : FIELDS.flatMap(({ name, field }) => {
        const [value, instead] = [written(reading[name]), written(offered[name])];
        return value === instead ? [] : [{ key, field, value, instead }];
      });
}

/** What the server says is wrong, by the name of what was sent. */
type FieldErrors = Readonly<Record<string, readonly string[]>>;

/** What nobody has to have worked out for them: the figures of a version that has gone to the customer stay what they were. */
const SETTLED = 'settled';

/**
 * Everything a person decides in a proposal, as one form: how long it is valid, the VAT, the terms, how single items read, and the mail it goes with. So the window knows whether something is unsaved, and what
 * is sent to be worked out, to be saved and to send the proposal with is always the same (`input`). Nothing is worked out here: the figures are the server's.
 *
 * After a version has gone to the customer nothing of it changes. When its mail came back, the address and the words of the mail can still be put right: the document is then sent as it is saved.
 *
 * It is made in an injection context (a field of the window), because it tells its changes as signals.
 */
export class ProposalDecisions implements Decisions<ProposalFigures, ProposalInput, ProposalVersion> {
  readonly form = new FormGroup({
    validityDays: filled('', validity),
    vatPercent: filled('', vatPercentage),
    paymentTerms: filled('', Validators.maxLength(MAX_TERMS_LINE)),
    deliveryTerms: filled('', Validators.maxLength(MAX_TERMS_LINE)),
    contactName: filled('', Validators.maxLength(MAX_CONTACT_NAME)),
    recipient: filled('', trimmed(Validators.email), Validators.maxLength(254)),
    cc: filled('', copies),
    subject: filled('', Validators.maxLength(MAX_PROPOSAL_SUBJECT)),
    body: filled('', Validators.maxLength(MAX_PROPOSAL_BODY)),
    /** How single items read. It is changed in the window of the item. */
    words: filled<readonly ProposalWords[]>([]),
    /** The terms and conditions, in their order. They are changed in a window of their own. */
    terms: filled<readonly ProposalTerms[]>([]),
  });

  private readonly changed = toSignal(this.form.events);
  /** The version the form was filled from. */
  private readonly version = signal<ProposalVersion | null>(null);
  private readonly items = signal<readonly ProposalItem[]>([]);

  /** Something was decided and is not saved. */
  readonly dirty = computed(() => {
    this.changed();
    return this.form.dirty;
  });
  readonly terms = computed(() => {
    this.changed();
    return this.form.controls.terms.value;
  });
  /** The tabs with something on them that is wrong, once the person has been there. */
  readonly wrong = computed<Readonly<Record<ProposalPart, boolean>>>(() => {
    this.changed();
    const isWrong = (part: ProposalPart): boolean =>
      PARTS[part].some((name) => {
        const control = this.form.controls[name];
        return control.touched && control.invalid;
      });
    return { items: isWrong('items'), terms: isWrong('terms'), message: isWrong('message') };
  });

  // --- in step with the server ----------------------------------------------------------------------------------------------------------

  /** Makes what is saved what the form holds. */
  fill(version: ProposalVersion): void {
    this.version.set(version);
    this.items.set(version.figures.items);
    this.form.reset({
      validityDays: written(version.validityDays) ?? '',
      vatPercent: written(version.vatPercent) ?? '',
      paymentTerms: version.paymentTerms ?? '',
      deliveryTerms: version.deliveryTerms ?? '',
      contactName: version.contactName ?? '',
      recipient: version.recipient ?? '',
      cc: version.cc.join(', '),
      subject: version.subject ?? '',
      body: version.body ?? '',
      words: version.words,
      terms: version.terms,
    });
  }

  /** The items are the ones the cost sheet has now. What the person decided stays. */
  follow(figures: ProposalFigures): void {
    this.items.set(figures.items);
  }

  // --- what a person decides --------------------------------------------------------------------------------------------------------------

  /** Has an item read like this. What was said about it before goes, also what was said of another offer and is not used any more. */
  reword(item: ProposalItem, reading: ProposalWording): void {
    const { words } = this.form.controls;
    const [before, now] = [words.value.filter((word) => word.key === item.key), wordsFor(item, reading)];
    if (JSON.stringify(before) !== JSON.stringify(now)) {
      words.markAsDirty();
      words.setValue([...words.value.filter((word) => word.key !== item.key), ...now]);
    }
  }

  setTerms(terms: readonly ProposalTerms[]): void {
    this.form.controls.terms.markAsDirty();
    this.form.controls.terms.setValue(terms);
  }

  // --- what is sent -----------------------------------------------------------------------------------------------------------------------

  /** Another one as soon as anything is decided that the figures, or what is pointed out about the words, depend on; null while something in it cannot be read. */
  readonly asked = computed(() => {
    this.changed();
    if (this.version()?.isChangeable !== true) {
      return SETTLED;
    }
    const unread = Object.entries(this.form.controls).some(([name, control]) => name !== 'recipient' && name !== 'cc' && control.invalid);
    return unread ? null : JSON.stringify(this.question());
  });

  /** What is sent to be worked out: everything but the addresses, which nothing depends on. */
  question(): ProposalInput {
    return { ...this.input(), recipient: null, cc: [] };
  }

  /** What is decided, as the server takes it. Of a version that has gone to the customer only the mail is what is on screen: everything else is what is saved. */
  input(): ProposalInput {
    const value = this.form.getRawValue();
    const mail = { recipient: textOrNull(value.recipient), cc: addressesOf(value.cc), subject: textOrNull(value.subject), body: textOrNull(value.body) };
    const version = this.version();
    if (version !== null && !version.isChangeable) {
      const { validityDays, vatPercent, paymentTerms, deliveryTerms, contactName } = version;
      return { validityDays, vatPercent, paymentTerms, deliveryTerms, contactName, ...mail, words: null, terms: null };
    }

    // The words of an item that is left out by now are the server's to keep, if it has them. Of one it never heard of there is nothing to say.
    const known = new Set([...this.items().map((item) => item.key), ...(version?.words ?? []).map((word) => word.key)]);
    return {
      validityDays: parseValidity(value.validityDays),
      vatPercent: parseVat(value.vatPercent),
      paymentTerms: textOrNull(value.paymentTerms),
      deliveryTerms: textOrNull(value.deliveryTerms),
      contactName: textOrNull(value.contactName),
      ...mail,
      words: value.words.filter((word) => known.has(word.key)),
      terms: value.terms,
    };
  }

  /** What a mail needs that is not there yet, by the name of its field; null when nothing is missing. The server asks for the same. */
  missing(number: string): FieldErrors | null {
    const { recipient, subject, body } = this.input();
    const errors: Record<string, readonly string[]> = {
      ...(recipient === null ? { recipient: ['Enter the address the proposal goes to.'] } : {}),
      ...(subject === null || !subject.toLowerCase().includes(number.toLowerCase()) ? { subject: [`The subject must contain the proposal number ${number}, so that the customer's reply can be found.`] } : {}),
      ...(body === null ? { body: ['Write the message that goes with the proposal.'] } : {}),
    };
    return Object.keys(errors).length === 0 ? null : errors;
  }

  // --- what is wrong ----------------------------------------------------------------------------------------------------------------------

  /**
   * The words of the server about what was sent, put where the form finds them. What has no field in the window itself, because it is changed in a window of its own (the wording of an item, a set of
   * terms), is a sentence that says what it is about.
   */
  place(errors: FieldErrors, sent: ProposalInput): FieldErrors {
    const placed: Record<string, readonly string[]> = {};
    for (const [name, messages] of Object.entries(errors)) {
      const about = this.aboutOf(name, sent);
      const place = about ?? name;
      placed[place] = [...(placed[place] ?? []), ...(about === null ? messages : messages.map((message) => `${about}: ${message}`))];
    }
    return placed;
  }

  /** The same as sentences, for where they do not stand beside a field. */
  sentences(errors: FieldErrors, sent: ProposalInput): readonly string[] {
    return [...new Set(Object.values(this.place(errors, sent)).flat())];
  }

  private aboutOf(name: string, sent: ProposalInput): string | null {
    const [, list, position] = /^(words|terms)(?:\[(\d+)\].*)?$/i.exec(name) ?? [];
    switch (list?.toLowerCase()) {
      case 'words': {
        const word = position === undefined ? undefined : sent.words?.[Number(position)];
        const item = this.items().find((one) => one.key === word?.key);
        return item === undefined ? 'The items' : `Item ${item.number}`;
      }
      case 'terms': {
        const terms = position === undefined ? undefined : sent.terms?.[Number(position)];
        return terms === undefined ? 'The terms and conditions' : `The terms "${terms.title || `number ${Number(position) + 1}`}"`;
      }
      default:
        return null;
    }
  }
}
