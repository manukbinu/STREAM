// What a record of Operations (a customer, a supplier) keeps beside its own fields, as its form holds it and its API sends it.
import type { Observable } from 'rxjs';

/** A point of contact. A row without an id has not been saved yet. */
export interface ContactRow {
  readonly id: number | null;
  readonly name: string;
  readonly number: string | null;
  readonly designation: string | null;
  readonly email: string | null;
}

/** A file the server has taken in: a record's picture, or the attachment of a document. */
export interface StoredFile {
  readonly id: number;
  readonly fileName: string;
  readonly contentType: string;
  readonly size: number;
}

/** A document kept with a record. A row without an id has not been saved yet. */
export interface DocumentRow {
  readonly id: number | null;
  readonly documentTypeId: number;
  readonly documentType: string;
  /** `yyyy-MM-dd`, or null when it does not expire. */
  readonly expiryDate: string | null;
  readonly file: StoredFile;
  readonly remarks: string | null;
}

/** A document type as a dropdown needs it. */
export interface DocumentTypeChoice {
  readonly id: number;
  readonly name: string;
}

/** Sends a file ahead of the record's own Save, which then names it by the id this answers with. */
export type SendFile = (file: File) => Observable<StoredFile>;

/** A set of terms and conditions with its wording. */
export interface TermsText {
  readonly id: number;
  readonly title: string;
  readonly body: string;
}
