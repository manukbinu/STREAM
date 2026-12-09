import type { Injector } from '@angular/core';

/** What the modal is for: an empty form, a form filled with a record, or the record's details read-only. */
export type ModalMode = 'create' | 'edit' | 'view';

/**
 * How big the panel is. `auto`, the default, picks `sm`, `md`, `lg` or `xl` from the content (see ModalSizing); `fullscreen` is
 * only ever asked for, for records such as a purchase order that need the whole window. On a phone every modal fills the screen.
 */
export type ModalSize = 'sm' | 'md' | 'lg' | 'xl' | 'fullscreen';

export type ModalStatusTone = 'neutral' | 'info' | 'success' | 'warning' | 'danger';

/** A short status shown beside the title, such as "Inactive". It is always text, never colour alone. */
export interface ModalStatus {
  readonly label: string;
  readonly tone?: ModalStatusTone;
}

/** What the header shows. A modal can change it while it is open (`ModalRef.updateHeader`), for example once a record has loaded. */
export interface ModalHeader {
  readonly title: string;
  readonly description?: string;
  /** The record this is about, such as its code: "NWT". */
  readonly recordLabel?: string;
  readonly status?: ModalStatus;
}

export interface ModalConfig<TData = unknown> extends ModalHeader {
  readonly mode?: ModalMode;
  /** `auto` unless the form sizes badly (or is a purchase order: `fullscreen`). */
  readonly size?: ModalSize | 'auto';
  /** Anything the content component needs; it reads it as `injectModal<TData>().data`. */
  readonly data?: TData;
  /** Create mode: the footer offers "Save and New". Read by the form modal (Stage 4). */
  readonly saveAndNew?: boolean;
  /** Whether a click on the dimmed page closes the modal. Default: yes for a read-only view and a confirmation, never for a form. */
  readonly closeOnBackdrop?: boolean;
  /** `alertdialog` is for a question that needs an answer (see ConfirmService). Default `dialog`. */
  readonly role?: 'dialog' | 'alertdialog';
  /** The injector the content component is created from, so it sees the providers of the screen that opened it. Default: the root. */
  readonly injector?: Injector;
}

/** A yes or no question (ConfirmService). */
export interface ConfirmOptions {
  readonly title: string;
  readonly message: string;
  /** The answer that goes ahead. Default "Confirm". */
  readonly confirmLabel?: string;
  /** The answer that does not. Default "Cancel". */
  readonly cancelLabel?: string;
  /** `danger` asks about something destructive or lossy; it makes the safe answer the emphasised one unless `emphasis` says otherwise. */
  readonly tone?: 'default' | 'danger';
  /**
   * Which answer is the filled button, sits last and has focus when the question appears. Default: the answer that goes ahead,
   * except for a `danger` question, where it is the safe one.
   */
  readonly emphasis?: 'confirm' | 'cancel';
}
