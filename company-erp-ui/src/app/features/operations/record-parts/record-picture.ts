import { DestroyRef, inject, signal, type Signal } from '@angular/core';
import { FileDownloads } from '@erp/core';
import { firstValueFrom } from 'rxjs';
import type { SendFile } from './record-rows';

export interface RecordPicture {
  /** The saved picture, fetched with the person's token and shown from memory; null while there is none to show. */
  readonly url: Signal<string | null>;
  /** The picture was taken off: stop showing the saved one. */
  forget(): void;
  /** The id of a chosen picture, which is sent first unless it already was, so that a Save that is tried again does not send it again. */
  send(picture: File): Promise<number>;
}

/**
 * The picture of the record a form is open on. Call it where `inject` works, with the address of the saved picture (null when there is
 * none to show) and how a chosen one is sent.
 */
export function injectRecordPicture(savedAt: string | null, upload: SendFile): RecordPicture {
  const downloads = inject(FileDownloads);
  const url = signal<string | null>(null);
  const sent = new WeakMap<File, number>();

  const forget = (): void => {
    const shown = url();
    if (shown !== null) {
      URL.revokeObjectURL(shown);
      url.set(null);
    }
  };
  inject(DestroyRef).onDestroy(forget);

  const showSaved = async (address: string): Promise<void> => {
    try {
      url.set(URL.createObjectURL(await downloads.read(address)));
    } catch {
      // The rest of the record is still there to work with.
      url.set(null);
    }
  };
  if (savedAt !== null) {
    void showSaved(savedAt);
  }

  return {
    url: url.asReadonly(),
    forget,
    async send(picture) {
      const known = sent.get(picture);
      if (known !== undefined) {
        return known;
      }

      const stored = await firstValueFrom(upload(picture));
      sent.set(picture, stored.id);
      return stored.id;
    },
  };
}
