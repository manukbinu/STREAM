import { Component } from '@angular/core';
import { TestBed } from '@angular/core/testing';
import { FormControl, ReactiveFormsModule, Validators } from '@angular/forms';
import { expectNoAxeViolations } from '../../../../testing/axe';
import { chooseFile } from '../../../../testing/images';
import { buttonByName, textOf } from '../../../../testing/dom';
import { FileUpload } from './file-upload';

@Component({
  imports: [ReactiveFormsModule, FileUpload],
  template: `<erp-file-upload label="Attachment" accept=".pdf,.docx" [maxBytes]="20" [formControl]="control" />`,
})
class Host {
  readonly control = new FormControl<File | null>(null, { validators: [Validators.required] });
}

const file = (name: string, content: string): File => new File([content], name);

describe('FileUpload', () => {
  function render() {
    const fixture = TestBed.createComponent(Host);
    fixture.detectChanges();
    const element = fixture.nativeElement as HTMLElement;
    const pick = (chosen: File) => {
      chooseFile(element, chosen);
      fixture.detectChanges();
    };
    return { fixture, host: fixture.componentInstance, element, pick };
  }

  it('takes a file of a kind that is accepted, and says its name', () => {
    const { host, element, pick } = render();

    pick(file('licence.pdf', 'content'));

    expect(host.control.value?.name).toBe('licence.pdf');
    expect(host.control.dirty).toBe(true);
    expect(textOf(element)).toContain('licence.pdf');
  });

  it('refuses a kind that is not accepted, and says why', () => {
    const { host, element, pick } = render();

    pick(file('program.exe', 'content'));

    expect(host.control.value).toBeNull();
    expect(textOf(element)).toContain('program.exe is not a kind of file that can be attached.');
  });

  it('refuses a file that is too large or empty', () => {
    const { host, element, pick } = render();

    pick(file('big.pdf', 'x'.repeat(21)));
    expect(textOf(element)).toContain('big.pdf is larger than');

    pick(file('empty.pdf', ''));
    expect(textOf(element)).toContain('empty.pdf is empty.');
    expect(host.control.value).toBeNull();
  });

  it('can take the file away again', () => {
    const { fixture, host, element, pick } = render();
    pick(file('licence.pdf', 'content'));

    buttonByName(element, 'Remove').click();
    fixture.detectChanges();

    expect(host.control.value).toBeNull();
  });

  it('has no accessibility violations', async () => {
    const { element } = render();

    await expectNoAxeViolations(element);
  });
});
