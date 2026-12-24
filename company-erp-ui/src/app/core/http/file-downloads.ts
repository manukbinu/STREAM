import { HttpClient, HttpParams } from '@angular/common/http';
import { DOCUMENT, Service, inject } from '@angular/core';
import type { FileExporter } from '@erp/ui/tokens';
import { firstValueFrom } from 'rxjs';

/** What is asked of a file's address besides the address itself: the filters of a list, the format. Nothing, null and the empty text are left out. */
export type DownloadParams = Readonly<Record<string, string | number | boolean | null | undefined>>;

/** A file as the server sent it: its bytes, and the name it gave it (`Content-Disposition`), if it gave one. */
export interface DownloadedFile {
  readonly blob: Blob;
  readonly fileName: string | null;
}

/** How long an address made for a file stays valid after it was handed to the browser: a new tab needs it while the file loads. */
const KEEP_ADDRESS_MS = 60_000;

/** The kinds a tab of the browser shows by itself and safely: a PDF and the pictures the server takes. Anything else is saved, whatever it was named. */
const SHOWN_IN_A_TAB = /^(application\/pdf|image\/(png|jpeg|webp))$/i;

/**
 * The name a `Content-Disposition` header gives the file: `filename*=UTF-8''RFQ%2012.pdf` (which wins) or `filename="RFQ 12.pdf"`. Nothing when it names none.
 * A name is only a name: the folders a server (or somebody else) might put in front of it are cut off.
 */
export function fileNameFrom(disposition: string | null | undefined): string | null {
  if (!disposition) {
    return null;
  }

  const encoded = /filename\*\s*=\s*(?:UTF-8|utf-8)''([^;]+)/i.exec(disposition)?.[1];
  let name: string | undefined;
  if (encoded !== undefined) {
    try {
      name = decodeURIComponent(encoded.trim());
    } catch {
      name = undefined;
    }
  }
  name ??= /filename\s*=\s*"([^"]*)"/i.exec(disposition)?.[1] ?? /filename\s*=\s*([^;]+)/i.exec(disposition)?.[1]?.trim();

  const bare = name?.split(/[\\/]/).pop()?.trim();
  return bare ? bare : null;
}

function paramsOf(values: DownloadParams | undefined): HttpParams {
  let params = new HttpParams();
  for (const [name, value] of Object.entries(values ?? {})) {
    if (value !== null && value !== undefined && value !== '') {
      params = params.set(name, String(value));
    }
  }
  return params;
}

/**
 * Files that only a signed-in person may read. A plain link or `<img src>` carries no token, so the file is asked for with `HttpClient`
 * (which adds the token and the working context) and then handed to the browser from memory. A file that is refused fails as any call does, with an
 * `ApiError` that says why (the interceptor reads the problem the server sent in place of the file).
 */
@Service()
export class FileDownloads implements FileExporter {
  private readonly http = inject(HttpClient);
  private readonly document = inject(DOCUMENT);

  /** The file's bytes. */
  read(url: string): Promise<Blob> {
    return firstValueFrom(this.http.get(url, { responseType: 'blob' }));
  }

  /** The file and the name the server gave it. `params` are what the server is asked: a list's filters, a format. */
  async fetch(url: string, params?: DownloadParams): Promise<DownloadedFile> {
    const response = await firstValueFrom(this.http.get(url, { responseType: 'blob', observe: 'response', params: paramsOf(params) }));
    return { blob: response.body ?? new Blob(), fileName: fileNameFrom(response.headers.get('Content-Disposition')) };
  }

  /** Saves the file to the person's computer under `fileName`. */
  async save(url: string, fileName: string): Promise<void> {
    this.keep(await this.read(url), fileName);
  }

  /** Saves the file under the name the server gave it, or `fallbackName` when it gave none. Says the name it was saved under. */
  async download(url: string, fallbackName: string, params?: DownloadParams): Promise<string> {
    const { blob, fileName } = await this.fetch(url, params);
    const name = fileName ?? fallbackName;
    this.keep(blob, name);
    return name;
  }

  /**
   * Shows the file in a tab of its own (a PDF to print): `opened`. When the browser does not let a tab open (a pop-up blocker), the file is saved instead,
   * and the answer is `saved`, so that the screen can say so. The address made for the tab is let go of a minute later.
   */
  async openInNewTab(url: string, fallbackName: string, params?: DownloadParams): Promise<'opened' | 'saved'> {
    const { blob, fileName } = await this.fetch(url, params);
    return this.show(blob, fileName ?? fallbackName);
  }

  /**
   * Lets the person look at a document: a PDF or a picture is shown in a tab of its own, and any other kind (a Word or Excel file, a .zip) is saved, because a tab can do nothing
   * with it. What the file is, is what the server said it is (its content type), not what it is called. Says which was done: `opened`, or `saved` (also when the browser does
   * not let a tab open).
   */
  async view(url: string, fallbackName: string): Promise<'opened' | 'saved'> {
    const { blob, fileName } = await this.fetch(url);
    const name = fileName ?? fallbackName;
    if (!SHOWN_IN_A_TAB.test(blob.type)) {
      this.keep(blob, name);
      return 'saved';
    }

    return this.show(blob, name);
  }

  /** Shows a file that is here already in a tab of its own: `opened`; or saves it when the browser does not let a tab open: `saved`. */
  show(blob: Blob, name: string): 'opened' | 'saved' {
    const address = URL.createObjectURL(blob);
    const opened = this.document.defaultView?.open(address, '_blank');
    if (!opened) {
      this.keepAddress(address, name);
      return 'saved';
    }

    setTimeout(() => URL.revokeObjectURL(address), KEEP_ADDRESS_MS);
    return 'opened';
  }

  /** Saves a file that is here already to the person's computer: what was asked for with a call of its own, such as a document made from what is on screen. */
  keep(blob: Blob, fileName: string): void {
    this.keepAddress(URL.createObjectURL(blob), fileName);
  }

  private keepAddress(address: string, fileName: string): void {
    const link = this.document.createElement('a');
    link.href = address;
    link.download = fileName;
    link.click();
    // The browser has the file as soon as the click is handled; the address is let go of just after.
    setTimeout(() => URL.revokeObjectURL(address), 1000);
  }
}
