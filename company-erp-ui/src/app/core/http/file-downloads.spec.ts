import { provideHttpClient } from '@angular/common/http';
import { HttpTestingController, provideHttpClientTesting } from '@angular/common/http/testing';
import { TestBed } from '@angular/core/testing';
import { afterEach, beforeEach, vi } from 'vitest';
import { FileDownloads, fileNameFrom } from './file-downloads';

describe('fileNameFrom', () => {
  it('reads the name the server gave, quoted or not', () => {
    expect(fileNameFrom('attachment; filename="RFQ 12.pdf"')).toBe('RFQ 12.pdf');
    expect(fileNameFrom('inline; filename=items.xlsx')).toBe('items.xlsx');
  });

  it('prefers the name that is encoded, because it can hold any letter', () => {
    expect(fileNameFrom('attachment; filename="RFQ.pdf"; filename*=UTF-8\'\'RFQ%20%C3%A9t%C3%A9.pdf')).toBe('RFQ été.pdf');
  });

  it('is nothing when the server named none, or the name cannot be read', () => {
    expect(fileNameFrom(null)).toBeNull();
    expect(fileNameFrom('attachment')).toBeNull();
    expect(fileNameFrom('attachment; filename=""')).toBeNull();
    expect(fileNameFrom("attachment; filename*=UTF-8''%E0%A4%A")).toBeNull();
  });

  it('is a name and nothing else: the folders in front of it are cut off', () => {
    expect(fileNameFrom('attachment; filename="../../etc/passwd"')).toBe('passwd');
    expect(fileNameFrom('attachment; filename="C:\\\\Users\\\\x\\\\a.pdf"')).toBe('a.pdf');
  });
});

describe('FileDownloads', () => {
  const clicked: HTMLAnchorElement[] = [];
  let created: string[];
  let revoked: string[];

  beforeEach(() => {
    vi.useFakeTimers({ toFake: ['setTimeout', 'clearTimeout'] });
    clicked.length = 0;
    created = [];
    revoked = [];
    URL.createObjectURL = vi.fn(() => {
      created.push(`blob:file-${created.length + 1}`);
      return created[created.length - 1];
    });
    URL.revokeObjectURL = vi.fn((address: string) => void revoked.push(address));
    vi.spyOn(HTMLAnchorElement.prototype, 'click').mockImplementation(function (this: HTMLAnchorElement) {
      clicked.push(this);
    });
    TestBed.configureTestingModule({ providers: [provideHttpClient(), provideHttpClientTesting()] });
  });

  afterEach(() => {
    vi.useRealTimers();
    vi.restoreAllMocks();
    TestBed.inject(HttpTestingController).verify();
  });

  const http = () => TestBed.inject(HttpTestingController);
  const downloads = () => TestBed.inject(FileDownloads);
  const pdf = () => new Blob(['%PDF'], { type: 'application/pdf' });

  describe('fetch', () => {
    it('asks for the file as bytes, with the parameters that have a value, and reads the name the server gave it', async () => {
      const answer = downloads().fetch('/api/v1/procurement/items/export', { format: 'pdf', search: 'bolt', productGroupId: 4, status: null, sortBy: undefined, q: '' });

      const request = http().expectOne((candidate) => candidate.url === '/api/v1/procurement/items/export');
      expect(request.request.method).toBe('GET');
      expect(request.request.responseType).toBe('blob');
      expect(request.request.params.keys().sort()).toEqual(['format', 'productGroupId', 'search']);
      expect(request.request.params.get('productGroupId')).toBe('4');
      request.flush(pdf(), { headers: { 'Content-Disposition': 'attachment; filename="Items 2026-12-13.pdf"' } });

      const file = await answer;
      expect(file.fileName).toBe('Items 2026-12-13.pdf');
      expect(file.blob).toBeInstanceOf(Blob);
    });

    it('has no name when the server gave none', async () => {
      const answer = downloads().fetch('/api/v1/x');
      http().expectOne('/api/v1/x').flush(pdf());

      expect((await answer).fileName).toBeNull();
    });
  });

  describe('download', () => {
    it('saves the file under the name the server gave it, and says which', async () => {
      const answer = downloads().download('/api/v1/x', 'Fallback.pdf');
      http().expectOne('/api/v1/x').flush(pdf(), { headers: { 'Content-Disposition': 'attachment; filename="From server.pdf"' } });

      expect(await answer).toBe('From server.pdf');
      expect(clicked.map((link) => link.download)).toEqual(['From server.pdf']);
      expect(clicked[0].href).toContain('blob:file-1');
    });

    it('saves it under the fallback name when the server gave none, and lets go of the address a moment later', async () => {
      const answer = downloads().download('/api/v1/x', 'Fallback.pdf');
      http().expectOne('/api/v1/x').flush(pdf());

      expect(await answer).toBe('Fallback.pdf');
      expect(revoked).toEqual([]);
      vi.advanceTimersByTime(1000);
      expect(revoked).toEqual(['blob:file-1']);
    });

    it('fails as a call does when the server refuses, and saves nothing', async () => {
      const answer = downloads().download('/api/v1/x', 'Fallback.pdf');
      http().expectOne('/api/v1/x').flush(new Blob(['no']), { status: 403, statusText: 'Forbidden' });

      await expect(answer).rejects.toBeTruthy();
      expect(clicked).toEqual([]);
    });
  });

  describe('save and read', () => {
    it('keeps working as they did: the bytes, and a file saved under the name it is given', async () => {
      const read = downloads().read('/api/v1/f/1');
      http().expectOne('/api/v1/f/1').flush(pdf());
      expect(await read).toBeInstanceOf(Blob);

      const saved = downloads().save('/api/v1/f/2', 'Mine.pdf');
      http().expectOne('/api/v1/f/2').flush(pdf());
      await saved;
      expect(clicked.map((link) => link.download)).toEqual(['Mine.pdf']);
    });
  });

  describe('openInNewTab', () => {
    it('opens the file in a tab of its own, and lets go of its address a minute later, not before', async () => {
      const open = vi.spyOn(window, 'open').mockReturnValue({} as Window);
      const answer = downloads().openInNewTab('/api/v1/x/print', 'Print.pdf', { search: 'bolt' });
      http().expectOne((candidate) => candidate.url === '/api/v1/x/print' && candidate.params.get('search') === 'bolt').flush(pdf());

      expect(await answer).toBe('opened');
      expect(open).toHaveBeenCalledWith('blob:file-1', '_blank');
      expect(clicked).toEqual([]);
      vi.advanceTimersByTime(59_000);
      expect(revoked).toEqual([]);
      vi.advanceTimersByTime(1000);
      expect(revoked).toEqual(['blob:file-1']);
    });

    it('saves the file instead, and says so, when the browser does not let a tab open', async () => {
      vi.spyOn(window, 'open').mockReturnValue(null);
      const answer = downloads().openInNewTab('/api/v1/x/print', 'Print.pdf');
      http().expectOne('/api/v1/x/print').flush(pdf(), { headers: { 'Content-Disposition': 'inline; filename="Items.pdf"' } });

      expect(await answer).toBe('saved');
      expect(clicked.map((link) => link.download)).toEqual(['Items.pdf']);
    });

    it('saves it under the fallback name when the server gave none', async () => {
      vi.spyOn(window, 'open').mockReturnValue(null);
      const answer = downloads().openInNewTab('/api/v1/x/print', 'Print.pdf');
      http().expectOne('/api/v1/x/print').flush(pdf());

      await answer;
      expect(clicked.map((link) => link.download)).toEqual(['Print.pdf']);
    });

    it('opens nothing when the server refuses', async () => {
      const open = vi.spyOn(window, 'open');
      const answer = downloads().openInNewTab('/api/v1/x/print', 'Print.pdf');
      http().expectOne('/api/v1/x/print').flush(new Blob(['no']), { status: 500, statusText: 'Server Error' });

      await expect(answer).rejects.toBeTruthy();
      expect(open).not.toHaveBeenCalled();
    });
  });

  describe('view', () => {
    it.each([
      ['a PDF', 'application/pdf'],
      ['a PNG picture', 'image/png'],
      ['a JPEG picture', 'image/jpeg'],
      ['a WebP picture', 'image/webp'],
    ])('shows %s in a tab of its own', async (_name, type) => {
      const open = vi.spyOn(window, 'open').mockReturnValue({} as Window);
      const answer = downloads().view('/api/v1/x/file', 'Document');
      http().expectOne('/api/v1/x/file').flush(new Blob(['x'], { type }));

      expect(await answer).toBe('opened');
      expect(open).toHaveBeenCalledWith('blob:file-1', '_blank');
      expect(clicked).toEqual([]);
      vi.advanceTimersByTime(60_000);
      expect(revoked).toEqual(['blob:file-1']);
    });

    it.each([
      ['a Word file', 'application/vnd.openxmlformats-officedocument.wordprocessingml.document'],
      ['an Excel file', 'application/vnd.ms-excel'],
      ['a .zip', 'application/zip'],
      ['a picture a tab might run', 'image/svg+xml'],
      ['a page', 'text/html'],
      ['something with no kind at all', ''],
    ])('saves %s and opens no tab, whatever it is called', async (_name, type) => {
      const open = vi.spyOn(window, 'open');
      const answer = downloads().view('/api/v1/x/file', 'Document');
      http().expectOne('/api/v1/x/file').flush(new Blob(['x'], { type }), { headers: { 'Content-Disposition': 'attachment; filename="RFQ-26-00001 Price breakdown.xlsx"' } });

      expect(await answer).toBe('saved');
      expect(open).not.toHaveBeenCalled();
      expect(clicked.map((link) => link.download)).toEqual(['RFQ-26-00001 Price breakdown.xlsx']);
    });

    it('saves a file the browser would not let a tab open, under the name the server gave it, else the fallback', async () => {
      vi.spyOn(window, 'open').mockReturnValue(null);
      const answer = downloads().view('/api/v1/x/file', 'Document.pdf');
      http().expectOne('/api/v1/x/file').flush(pdf());

      expect(await answer).toBe('saved');
      expect(clicked.map((link) => link.download)).toEqual(['Document.pdf']);
    });

    it('shows nothing when the server refuses', async () => {
      const open = vi.spyOn(window, 'open');
      const answer = downloads().view('/api/v1/x/file', 'Document');
      http().expectOne('/api/v1/x/file').flush(new Blob(['no']), { status: 403, statusText: 'Forbidden' });

      await expect(answer).rejects.toBeTruthy();
      expect(open).not.toHaveBeenCalled();
      expect(clicked).toEqual([]);
    });
  });
});
