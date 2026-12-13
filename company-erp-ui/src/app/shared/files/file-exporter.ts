import { InjectionToken } from '@angular/core';

/** What a list or a record asks of the server for a file: its filters, its search, its sort, a format. Nothing, null and the empty text are left out. */
export type ExportParams = Readonly<Record<string, string | number | boolean | null | undefined>>;

/**
 * What the library needs to make a file of a list or a record, and nothing more: the application provides the real one (it asks the server with the
 * person's token, over `HttpClient`), so the library never touches HTTP. A file that is refused fails with an error whose `message` says why, in words.
 */
export interface FileExporter {
  /** Saves the file the address answers with, under the name the server gives it, or `fallbackName` when it gives none. Says the name it was saved under. */
  download(url: string, fallbackName: string, params?: ExportParams): Promise<string>;
  /** Shows the file in a tab of its own (a PDF to print). When the browser will not open one, the file is saved instead, and the answer is `saved`. */
  openInNewTab(url: string, fallbackName: string, params?: ExportParams): Promise<'opened' | 'saved'>;
}

const NONE = 'No file exporter has been provided.';

/** Until the application provides one, nothing can be exported, and trying says so: the library works on its own (UI kit, tests). */
export const FILE_EXPORTER = new InjectionToken<FileExporter>('FILE_EXPORTER', {
  factory: () => ({
    download: () => Promise.reject(new Error(NONE)),
    openInNewTab: () => Promise.reject(new Error(NONE)),
  }),
});
