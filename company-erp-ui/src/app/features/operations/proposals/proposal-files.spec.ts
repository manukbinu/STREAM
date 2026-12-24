import { TestBed } from '@angular/core/testing';
import { ApiError } from '@erp/core';
import { afterEach, vi } from 'vitest';
import { expectNoAxeViolations } from '../../../../testing/axe';
import { buttonByName, textOf, wordsOf } from '../../../../testing/dom';
import { proposalFile, sentFile } from '../../../../testing/proposal';
import { ProposalFiles } from './proposal-files';
import { MAX_PROPOSAL_FILES, type ProposalFile } from './proposal-models';

describe('ProposalFiles', () => {
  afterEach(() => {
    document.body.innerHTML = '';
  });

  function render(files: readonly ProposalFile[], canAttach = true) {
    const attach = vi.fn<(file: File) => Promise<void>>().mockResolvedValue(undefined);
    const fixture = TestBed.createComponent(ProposalFiles);
    document.body.append(fixture.nativeElement);
    fixture.componentRef.setInput('files', files);
    fixture.componentRef.setInput('latest', 1);
    fixture.componentRef.setInput('canAttach', canAttach);
    fixture.componentRef.setInput('attach', attach);
    fixture.detectChanges();
    const element = fixture.nativeElement as HTMLElement;
    const box = () => element.querySelector('input[type="file"]') as HTMLInputElement;
    const choose = async () => {
      Object.defineProperty(box(), 'files', { value: [new File(['x'], 'drawing.pdf', { type: 'application/pdf' })], configurable: true });
      box().dispatchEvent(new Event('change', { bubbles: true }));
      await fixture.whenStable();
    };
    return { fixture, element, attach, box, choose };
  }

  it('says of every file where it is from and which version it belongs to', async () => {
    const { element } = render([sentFile(21, 'pdf'), proposalFile(30, { revision: null }), proposalFile(31, { kind: 'mail' }), proposalFile(32, { kind: 'order' })]);

    const rows = [...element.querySelectorAll('tbody tr')].map((row) => wordsOf(row));
    expect(rows[0]).toContain('PRP-26-00001.pdf');
    expect(['Sent to the customer', 'Attached here', 'Came by mail', "The customer's order"].map((origin, index) => rows[index].includes(origin))).toEqual([true, true, true, true]);
    expect(rows[1]).toContain('Revision 1');
    expect(textOf(element)).toContain('It is not sent to the customer.');
    await expectNoAxeViolations(element);
  });

  it('sends a file as soon as it is chosen, and says why one was refused', async () => {
    const { fixture, element, attach, choose } = render([]);
    attach.mockRejectedValueOnce(new ApiError(400, 'proposal_file.type', 'Not valid.', { file: ['This kind of file is not taken.'] }));

    await choose();
    fixture.detectChanges();
    expect(attach).toHaveBeenCalledExactlyOnceWith(expect.objectContaining({ name: 'drawing.pdf' }));
    expect(textOf(element)).toContain('This kind of file is not taken.');

    await choose();
    fixture.detectChanges();
    expect(textOf(element)).not.toContain('This kind of file is not taken.');
  });

  it('takes no more than a version can have', () => {
    const { box, element } = render(Array.from({ length: MAX_PROPOSAL_FILES }, (_, index) => proposalFile(100 + index, { revision: 1 })));

    expect(box().disabled).toBe(true);
    expect(textOf(element)).toContain(`At most ${MAX_PROPOSAL_FILES} files`);
  });

  it('downloads any of them, and takes out only one that can be', () => {
    const { fixture, element } = render([sentFile(21, 'pdf'), proposalFile(30)]);
    const removed = vi.fn();
    const downloaded = vi.fn();
    fixture.componentInstance.remove.subscribe(removed);
    fixture.componentInstance.download.subscribe(downloaded);

    buttonByName(element, 'Download, PRP-26-00001.pdf').click();
    buttonByName(element, 'Remove, note-30.pdf').click();

    expect(downloaded).toHaveBeenCalledExactlyOnceWith(expect.objectContaining({ id: 21 }));
    expect(removed).toHaveBeenCalledExactlyOnceWith(expect.objectContaining({ id: 30 }));
    expect(element.querySelector('button[aria-label="Remove, PRP-26-00001.pdf"]')).toBeNull();
    expect(render([proposalFile(30)], false).element.querySelector('button[aria-label^="Remove"]')).toBeNull();
  });
});
