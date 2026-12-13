import { Component } from '@angular/core';
import { TestBed } from '@angular/core/testing';
import { FormControl, ReactiveFormsModule, Validators } from '@angular/forms';
import { expectNoAxeViolations } from '../../../../testing/axe';
import { chooseFile, chooseFiles, dropFiles } from '../../../../testing/images';
import { buttonByName, textOf } from '../../../../testing/dom';
import { FileUpload } from './file-upload';

@Component({
  imports: [ReactiveFormsModule, FileUpload],
  template: `<erp-file-upload label="Attachment" accept=".pdf,.docx" [maxBytes]="20" [formControl]="control" />`,
})
class Host {
  readonly control = new FormControl<File | null>(null, { validators: [Validators.required] });
}

@Component({
  imports: [ReactiveFormsModule, FileUpload],
  template: `<erp-file-upload label="Files" accept=".pdf,.xlsx" multiple [maxFiles]="2" [maxBytes]="20" [formControl]="control" />`,
})
class ManyHost {
  readonly control = new FormControl<readonly File[] | null>(null, { validators: [Validators.required] });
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
  describe('with several files', () => {
    function renderMany() {
      const fixture = TestBed.createComponent(ManyHost);
      fixture.detectChanges();
      const element = fixture.nativeElement as HTMLElement;
      const settle = () => fixture.detectChanges();
      return { fixture, host: fixture.componentInstance, element, settle };
    }

    const names = (control: FormControl<readonly File[] | null>) => control.value?.map((each) => each.name) ?? null;

    it('lets the chooser take more than one file, and says how many it takes', () => {
      const { element } = renderMany();

      expect(element.querySelector<HTMLInputElement>('input[type="file"]')?.multiple).toBe(true);
      expect(textOf(element)).toContain('Drop up to 2 files here, up to 20 B each.');
      expect(textOf(element)).toContain('Choose files');
    });

    it('takes two files chosen at once, and holds them as a list', () => {
      const { host, element, settle } = renderMany();

      chooseFiles(element, [file('enquiry.pdf', 'pdf'), file('items.xlsx', 'xlsx')]);
      settle();

      expect(names(host.control)).toEqual(['enquiry.pdf', 'items.xlsx']);
      expect(host.control.dirty).toBe(true);
      expect(textOf(element)).toContain('enquiry.pdf');
      expect(textOf(element)).toContain('items.xlsx');
    });

    it('takes a second file after the first, and then offers no more', () => {
      const { host, element, settle } = renderMany();
      chooseFiles(element, [file('enquiry.pdf', 'pdf')]);
      settle();
      expect(textOf(element)).toContain('Add another file');

      chooseFiles(element, [file('items.xlsx', 'xlsx')]);
      settle();

      expect(names(host.control)).toEqual(['enquiry.pdf', 'items.xlsx']);
      expect(textOf(element)).not.toContain('Add another file');
    });

    it('takes the files that fit and says so about the one that does not', () => {
      const { host, element, settle } = renderMany();

      chooseFiles(element, [file('a.pdf', 'a'), file('b.pdf', 'b'), file('c.pdf', 'c')]);
      settle();

      expect(names(host.control)).toEqual(['a.pdf', 'b.pdf']);
      expect(textOf(element)).toContain('Only 2 files can be added.');
    });

    it('takes the files that are right, and says what is wrong with the one that is not', () => {
      const { host, element, settle } = renderMany();

      chooseFiles(element, [file('program.exe', 'x'), file('items.xlsx', 'xlsx'), file('big.pdf', 'x'.repeat(21))]);
      settle();

      expect(names(host.control)).toEqual(['items.xlsx']);
      // The first thing that is wrong is what is said.
      expect(textOf(element)).toContain('program.exe is not a kind of file that can be attached.');
    });

    it('takes the same file once, however often it is chosen', () => {
      const { host, element, settle } = renderMany();
      const same = file('enquiry.pdf', 'pdf');

      chooseFiles(element, [same]);
      chooseFiles(element, [same]);
      settle();

      expect(names(host.control)).toEqual(['enquiry.pdf']);
      expect(textOf(element)).not.toContain('Only 2 files');
    });

    it('takes the files that are dropped on it', () => {
      const { host, element, settle } = renderMany();

      dropFiles(element, [file('enquiry.pdf', 'pdf'), file('items.xlsx', 'xlsx')]);
      settle();

      expect(names(host.control)).toEqual(['enquiry.pdf', 'items.xlsx']);
    });

    it('takes a file away by its own button, by name, and holds nothing at all when the last is gone', () => {
      const { host, element, settle } = renderMany();
      chooseFiles(element, [file('enquiry.pdf', 'pdf'), file('items.xlsx', 'xlsx')]);
      settle();

      buttonByName(element, 'Remove enquiry.pdf').click();
      settle();
      expect(names(host.control)).toEqual(['items.xlsx']);

      buttonByName(element, 'Remove items.xlsx').click();
      settle();
      expect(host.control.value).toBeNull();
      expect(host.control.invalid).toBe(true);
    });

    it('is required until there is a file', () => {
      const { host, element, settle } = renderMany();
      expect(host.control.invalid).toBe(true);

      chooseFiles(element, [file('enquiry.pdf', 'pdf')]);
      settle();

      expect(host.control.valid).toBe(true);
    });

    it('shows the names of what it holds when it is only read', () => {
      const { fixture, host, element } = renderMany();
      host.control.setValue([file('enquiry.pdf', 'pdf'), file('items.xlsx', 'xlsx')]);
      fixture.detectChanges();

      expect(element.querySelectorAll('li').length).toBe(2);
    });

    it('has no accessibility violations, empty or with files', async () => {
      const { element, settle } = renderMany();
      await expectNoAxeViolations(element);

      chooseFiles(element, [file('enquiry.pdf', 'pdf'), file('items.xlsx', 'xlsx')]);
      settle();
      await expectNoAxeViolations(element);
    });
  });
});
