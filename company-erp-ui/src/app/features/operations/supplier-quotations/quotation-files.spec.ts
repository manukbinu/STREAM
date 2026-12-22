import { Component, signal } from '@angular/core';
import { TestBed } from '@angular/core/testing';
import { ApiError } from '@erp/core';
import { Subject, of, throwError, type Observable } from 'rxjs';
import { afterEach, vi } from 'vitest';
import { expectNoAxeViolations } from '../../../../testing/axe';
import { buttonByName, textOf } from '../../../../testing/dom';
import { answeredSheet, quotationFile } from '../../../../testing/quotation';
import { QuotationFiles } from './quotation-files';
import { MAX_PERSON_FILES, type QuotationFile } from './quotation-models';

@Component({
  imports: [QuotationFiles],
  template: `
    <erp-quotation-files
      [saved]="saved()"
      [attached]="attached()"
      [versionNumber]="versionNumber()"
      [pricesOf]="pricesOf()"
      [editable]="editable()"
      [mayEdit]="mayEdit()"
      [busy]="busy()"
      [upload]="upload"
      (attachedChange)="attached.set($event)"
      (download)="done.push('download ' + $event.id)"
      (usePrices)="done.push('use ' + $event.id)"
      (recordRevision)="done.push('record ' + $event.id)"
    />
  `,
})
class Host {
  readonly saved = signal<readonly QuotationFile[]>([]);
  readonly attached = signal<readonly QuotationFile[]>([]);
  readonly versionNumber = signal<number | null>(0);
  readonly pricesOf = signal<ReadonlyMap<number, number>>(new Map());
  readonly editable = signal(true);
  readonly mayEdit = signal(true);
  readonly busy = signal(false);
  readonly done: string[] = [];
  answer: Observable<QuotationFile> = new Subject<QuotationFile>();
  readonly sent: File[] = [];
  readonly upload = (file: File): Observable<QuotationFile> => {
    this.sent.push(file);
    return this.answer;
  };
}

describe('QuotationFiles', () => {
  async function settle() {
    for (let round = 0; round < 8; round++) {
      TestBed.tick();
      await Promise.resolve();
    }
  }

  async function render(setup: (host: Host) => void = () => undefined) {
    const fixture = TestBed.createComponent(Host);
    document.body.append(fixture.nativeElement);
    setup(fixture.componentInstance);
    fixture.detectChanges();
    await settle();
    return { fixture, host: fixture.componentInstance, element: fixture.nativeElement as HTMLElement };
  }

  afterEach(() => {
    document.body.innerHTML = '';
  });

  const rowOf = (element: HTMLElement, name: string) => [...element.querySelectorAll<HTMLElement>('tbody tr')].find((row) => textOf(row).includes(name)) as HTMLElement;
  const menuItems = () => [...document.querySelectorAll<HTMLElement>('.cdk-overlay-container [role="menuitem"]')];

  /** Does what a row offers, from its buttons or from its menu. */
  async function press(element: HTMLElement, name: string, action: string) {
    const button = [...rowOf(element, name).querySelectorAll('button')].find((candidate) => candidate.getAttribute('aria-label') === `${action}, ${name}`);
    if (button) {
      button.click();
    } else {
      buttonByName(rowOf(element, name), `More actions, ${name}`).click();
      await vi.waitFor(() => expect(menuItems().length).toBeGreaterThan(0));
      (menuItems().find((item) => textOf(item) === action) as HTMLElement).click();
    }
    await settle();
  }

  async function choose(element: HTMLElement, file: File) {
    const box = element.querySelector('input[type="file"]') as HTMLInputElement;
    Object.defineProperty(box, 'files', { value: [file], configurable: true });
    box.dispatchEvent(new Event('change', { bubbles: true }));
    await settle();
  }

  const own = quotationFile(21, { fileName: 'notes.pdf', kind: 'person' });

  it('lists every file with what it is, where it is from and the version it belongs to', async () => {
    const { element } = await render((host) => {
      host.saved.set([quotationFile(11, { fileName: 'offer.pdf' }), quotationFile(12, { fileName: 'enquiry.xlsx', kind: 'sheet', versionNumber: 1 }), own]);
      host.attached.set([own]);
    });

    expect(textOf(rowOf(element, 'offer.pdf'))).toContain('PDF');
    expect(textOf(rowOf(element, 'offer.pdf'))).toContain('Came by mail');
    expect(textOf(rowOf(element, 'enquiry.xlsx'))).toContain('Sent to the supplier');
    expect(textOf(rowOf(element, 'enquiry.xlsx'))).toContain('Revision 1');
    expect(textOf(rowOf(element, 'notes.pdf'))).toContain('Attached here');
    expect(element.querySelectorAll('tbody tr').length).toBe(3);
  });

  it('gives a file, and takes away only one that a person attached to the version that is shown', async () => {
    const other = quotationFile(22, { fileName: 'older.pdf', kind: 'person', versionNumber: 0 });
    const { element, host } = await render((each) => {
      each.versionNumber.set(1);
      each.saved.set([other, { ...own, versionNumber: 1 }]);
      each.attached.set([{ ...own, versionNumber: 1 }]);
    });

    await press(element, 'older.pdf', 'Download');
    expect(host.done).toEqual(['download 22']);
    expect(textOf(rowOf(element, 'older.pdf'))).not.toContain('Remove');

    await press(element, 'notes.pdf', 'Remove');
    // It is gone from here before it is saved: the form's list stands in for the saved one.
    expect(rowOf(element, 'notes.pdf')).toBeUndefined();
    expect(host.attached()).toEqual([]);
  });

  it('sends a file as soon as it is chosen, and holds it until the quotation is saved', async () => {
    const answer = new Subject<QuotationFile>();
    const { element, host } = await render((each) => (each.answer = answer));
    expect(textOf(element)).toContain('Add a file to Original');

    await choose(element, new File(['x'], 'offer.pdf', { type: 'application/pdf' }));
    expect(host.sent.map((file) => file.name)).toEqual(['offer.pdf']);

    answer.next(quotationFile(31, { fileName: 'offer.pdf', kind: 'person', versionNumber: null }));
    answer.complete();
    await settle();

    expect(host.attached().map((file) => file.id)).toEqual([31]);
    const row = rowOf(element, 'offer.pdf');
    expect(textOf(row)).toContain('Not saved yet');
    // It cannot be fetched from a quotation that does not have it yet.
    expect([...row.querySelectorAll('button')].map((button) => button.getAttribute('aria-label'))).toEqual(['Remove, offer.pdf']);
  });

  it('says why a file was not taken, in the server\'s words, and takes the next one', async () => {
    const { element, host } = await render((each) => (each.answer = throwError(() => new ApiError(400, 'validation', 'x', { file: ['This kind of file is not taken.'] }))));

    await choose(element, new File(['x'], 'offer.pdf', { type: 'application/pdf' }));
    expect(textOf(element)).toContain('This kind of file is not taken.');
    expect(host.attached()).toEqual([]);

    host.answer = of(quotationFile(31, { fileName: 'offer.pdf', kind: 'person', versionNumber: null }));
    await choose(element, new File(['x'], 'offer.pdf', { type: 'application/pdf' }));
    expect(textOf(element)).not.toContain('This kind of file is not taken.');
    expect(host.attached().map((file) => file.id)).toEqual([31]);
  });

  it('does not even send a file of a kind that is never taken', async () => {
    const { element, host } = await render();

    await choose(element, new File(['x'], 'setup.exe'));

    expect(textOf(element)).toContain('setup.exe is not a kind of file that can be attached.');
    expect(host.sent).toEqual([]);
  });

  it('takes no more files than a version may have', async () => {
    const files = Array.from({ length: MAX_PERSON_FILES }, (_, index) => quotationFile(100 + index, { kind: 'person' }));
    const { element } = await render((host) => {
      host.saved.set(files);
      host.attached.set(files);
    });

    expect(textOf(element)).toContain(`At most ${MAX_PERSON_FILES} files can be attached to one version.`);
    expect((element.querySelector('input[type="file"]') as HTMLInputElement).disabled).toBe(true);
  });

  it('says of our own sheet that came back what became of its prices, and offers them', async () => {
    const { element, host } = await render((each) => {
      each.saved.set([answeredSheet(12), answeredSheet(13, { canUsePrices: false, canRecordAsRevision: false })]);
      each.pricesOf.set(new Map([[13, 1]]));
    });
    expect(textOf(rowOf(element, 'sheet-12.xlsx'))).toContain('Our sheet of Original, filled in. Its prices are not in the quotation.');
    expect(textOf(rowOf(element, 'sheet-13.xlsx'))).toContain('The prices of Revision 1 were read from it.');

    await press(element, 'sheet-12.xlsx', 'Use these prices');
    await press(element, 'sheet-12.xlsx', 'Record as a new revision');
    expect(host.done).toEqual(['use 12', 'record 12']);
  });

  it('only gives the files to a person who may look and no more', async () => {
    const { element } = await render((host) => {
      host.saved.set([answeredSheet(12)]);
      host.mayEdit.set(false);
      host.editable.set(false);
    });

    expect(element.querySelector('input[type="file"]')).toBeNull();
    expect([...element.querySelectorAll('tbody button')].map((button) => button.getAttribute('aria-label'))).toEqual(['Download, sheet-12.xlsx']);
  });

  it('says what will be here when there are none, and where a new quotation\'s file goes', async () => {
    const { element } = await render((host) => host.versionNumber.set(null));

    expect(textOf(element)).toContain('No files yet');
    expect(textOf(element)).toContain('Add a file');
  });

  it('has nothing an accessibility check can fault', async () => {
    const { element } = await render((host) => {
      host.saved.set([answeredSheet(12), own]);
      host.attached.set([own]);
    });

    await expectNoAxeViolations(element);
  });
});
