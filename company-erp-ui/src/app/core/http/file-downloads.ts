import { HttpClient } from '@angular/common/http';
import { DOCUMENT, Service, inject } from '@angular/core';
import { firstValueFrom } from 'rxjs';

/**
 * Files that only a signed-in person may read. A plain link or `<img src>` carries no token, so the file is asked for with `HttpClient`
 * (which adds the token and the working context) and then handed to the browser from memory.
 */
@Service()
export class FileDownloads {
  private readonly http = inject(HttpClient);
  private readonly document = inject(DOCUMENT);

  /** The file's bytes. */
  read(url: string): Promise<Blob> {
    return firstValueFrom(this.http.get(url, { responseType: 'blob' }));
  }

  /** Saves the file to the person's computer under `fileName`. */
  async save(url: string, fileName: string): Promise<void> {
    const address = URL.createObjectURL(await this.read(url));
    const link = this.document.createElement('a');
    link.href = address;
    link.download = fileName;
    link.click();
    // The browser has the file as soon as the click is handled; the address is let go of just after.
    setTimeout(() => URL.revokeObjectURL(address), 1000);
  }
}
