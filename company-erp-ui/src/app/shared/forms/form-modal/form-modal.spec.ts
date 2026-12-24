import { Component, ErrorHandler, signal } from '@angular/core';
import { TestBed } from '@angular/core/testing';
import { FormArray, FormControl, FormGroup, ReactiveFormsModule, Validators } from '@angular/forms';
import { lastValueFrom } from 'rxjs';
import { afterEach, beforeEach, vi } from 'vitest';
import { expectNoAxeViolations } from '../../../../testing/axe';
import { injectModal } from '../../modal/inject-modal';
import { ModalService } from '../../modal/modal-service';
import type { ModalConfig } from '../../modal/modal-types';
import { NotificationService } from '../../overlays/toast/notification-service';
import { DEFAULT_UI_TEXT } from '../../ui-text';
import { Button } from '../../components/button/button';
import { Checkbox } from '../checkbox/checkbox';
import { DatePicker } from '../date-picker/date-picker';
import { FormSection } from '../form-section/form-section';
import { TextInput } from '../text-input/text-input';
import { Textarea } from '../textarea/textarea';
import { FormModal } from './form-modal';
import type { FormSaveResult } from './form-save-result';

/** A record that is completed while its window is open: there is nothing left to save then, until it is changed again. */
@Component({
  selector: 'erp-test-completing',
  imports: [ReactiveFormsModule, FormModal, FormSection, TextInput, Button],
  template: `
    <erp-form-modal [form]="form" [save]="save" canEdit [closeOnly]="completed()">
      <erp-form-section heading="Identity"><erp-text-input label="Name" [readonly]="completed()" formControlName="name" /></erp-form-section>
      @if (completed()) {
        <erp-button erpFormModalActions (action)="completed.set(false)">Change again</erp-button>
      } @else {
        <erp-button erpFormModalActions (action)="completed.set(true)">Complete</erp-button>
      }
    </erp-form-modal>
  `,
})
class CompletingForm {
  private readonly data = injectModal<{ completed: boolean; save: (value: unknown) => Promise<FormSaveResult> }>().data;
  protected readonly completed = signal(this.data.completed);
  protected readonly form = new FormGroup({ name: new FormControl('Northwind', { nonNullable: true }) });
  protected readonly save = (value: unknown) => this.data.save(value);
}

/** What a test hands to the form it opens: how saving ends, and where to report what the form said. */
interface RecordData {
  save: (value: unknown) => Promise<FormSaveResult>;
  initial?: Partial<{ name: string; code: string; country: string; notes: string; active: boolean }>;
  canEdit?: boolean;
  successMessage?: string;
  keep?: string[];
  saveLabel?: string;
  saved: unknown[];
  edits: { count: number };
  groupCheck?: boolean;
}

@Component({
  selector: 'erp-test-record',
  imports: [ReactiveFormsModule, FormModal, FormSection, TextInput, Textarea, Checkbox],
  template: `
    <erp-form-modal
      [form]="form"
      [save]="save"
      [successMessage]="data.successMessage"
      [saveLabel]="data.saveLabel"
      [keepOnSaveAndNew]="data.keep ?? []"
      [canEdit]="data.canEdit ?? false"
      (saved)="data.saved.push($event)"
      (editRequested)="data.edits.count = data.edits.count + 1"
    >
      <erp-form-section heading="Identity">
        <erp-text-input label="Name" formControlName="name" />
        <erp-text-input label="Code" formControlName="code" />
      </erp-form-section>
      <erp-form-section heading="Details">
        <erp-text-input label="Country" formControlName="country" />
        <erp-checkbox label="Active" formControlName="active" />
        <erp-textarea label="Notes" erpFormSpan="full" formControlName="notes" />
      </erp-form-section>
    </erp-form-modal>
  `,
})
class RecordForm {
  protected readonly data = injectModal<RecordData>().data;

  protected readonly form = new FormGroup(
    {
      name: new FormControl('', { nonNullable: true, validators: [Validators.required] }),
      code: new FormControl('', { nonNullable: true, validators: [Validators.required, Validators.maxLength(5)] }),
      country: new FormControl('', { nonNullable: true }),
      active: new FormControl(false, { nonNullable: true }),
      notes: new FormControl('', { nonNullable: true }),
    },
    { validators: this.data.groupCheck ? [(group) => (group.get('name')?.value === group.get('code')?.value && group.get('name')?.value ? { mismatch: true } : null)] : [] },
  );

  protected readonly save = (value: unknown) => this.data.save(value);

  constructor() {
    if (this.data.initial) {
      this.form.patchValue(this.data.initial);
    }
  }
}

/** A form with a group inside a group and lines in an array: the nested containers of a purchase order. */
@Component({
  selector: 'erp-test-lines',
  imports: [ReactiveFormsModule, FormModal, FormSection, TextInput],
  template: `
    <erp-form-modal [form]="form" [save]="save">
      <erp-form-section heading="Supplier" formGroupName="supplier">
        <erp-text-input label="Supplier name" formControlName="name" />
      </erp-form-section>
      <erp-form-section heading="Lines" formArrayName="lines">
        @for (line of lines.controls; track $index) {
          <ng-container [formGroupName]="$index">
            <erp-text-input [label]="'Item ' + ($index + 1)" formControlName="item" />
            <erp-text-input [label]="'Quantity ' + ($index + 1)" formControlName="quantity" />
          </ng-container>
        }
      </erp-form-section>
    </erp-form-modal>
  `,
})
class LinesForm {
  private readonly data = injectModal<{ save: (value: unknown) => Promise<FormSaveResult> }>().data;
  protected readonly lines = new FormArray([
    new FormGroup({ item: new FormControl('Pipe', { nonNullable: true }), quantity: new FormControl('2', { nonNullable: true, validators: [Validators.required] }) }),
    new FormGroup({ item: new FormControl('Valve', { nonNullable: true }), quantity: new FormControl('5', { nonNullable: true, validators: [Validators.required] }) }),
  ]);
  protected readonly form = new FormGroup({ supplier: new FormGroup({ name: new FormControl('', { nonNullable: true, validators: [Validators.required] }) }), lines: this.lines });
  protected readonly save = (value: unknown) => this.data.save(value);
}

/** A record that has actions of its own, written in the form and shown in the footer; and a date, for what Enter does in it. */
@Component({
  selector: 'erp-test-actions',
  imports: [ReactiveFormsModule, FormModal, FormSection, TextInput, DatePicker, Button],
  template: `
    <erp-form-modal [form]="form" [save]="save" [canEdit]="true">
      <erp-form-section heading="Identity">
        <erp-text-input label="Name" formControlName="name" />
        <erp-date-picker label="Start date" formControlName="start" />
      </erp-form-section>
      @if (data.withActions) {
        <erp-button erpFormModalActions (action)="data.pressed.push('open')">Open year</erp-button>
      }
      @if (data.withActions) {
        <erp-button erpFormModalActions (action)="data.pressed.push('lock')">Lock year</erp-button>
      }
    </erp-form-modal>
  `,
})
class ActionsForm {
  protected readonly data = injectModal<{ withActions: boolean; pressed: string[]; save: (value: unknown) => Promise<FormSaveResult> }>().data;
  protected readonly form = new FormGroup({
    name: new FormControl('Northwind', { nonNullable: true }),
    start: new FormControl<string | null>('2026-01-01'),
  });
  protected readonly save = (value: unknown) => this.data.save(value);
}

describe('FormModal', () => {
  let modals: ModalService;
  let data: RecordData;

  const overlay = () => document.querySelector('.cdk-overlay-container') as HTMLElement;
  const dialogs = () => [...overlay().querySelectorAll('[role="dialog"], [role="alertdialog"]')];
  const field = (label: string) => {
    const labelled = [...overlay().querySelectorAll<HTMLLabelElement>('label')].find((candidate) => candidate.textContent?.trim().startsWith(label));
    return overlay().querySelector(`#${labelled?.htmlFor}`) as HTMLInputElement | HTMLTextAreaElement;
  };
  const footerButton = (label: string) =>
    [...overlay().querySelectorAll<HTMLButtonElement>('.footer button')].find((button) => (button.getAttribute('aria-label') ?? button.textContent)?.trim() === label) as HTMLButtonElement;
  const messages = () => [...overlay().querySelectorAll('.body .error')].map((error) => error.textContent?.trim());
  const alert = () => overlay().querySelector('.body erp-alert') as HTMLElement | null;

  async function settle() {
    for (let round = 0; round < 10; round++) {
      TestBed.tick();
      await Promise.resolve();
    }
  }

  function open(config: Partial<ModalConfig<RecordData>> = {}) {
    const ref = modals.open<RecordForm, unknown, RecordData>(RecordForm, { title: 'Add company', mode: 'create', data, ...config });
    return ref;
  }

  async function type(label: string, text: string) {
    const target = field(label);
    target.value = text;
    target.dispatchEvent(new Event('input', { bubbles: true }));
    await settle();
  }

  const press = async (label: string) => {
    footerButton(label).click();
    await settle();
  };

  const toasts = () => TestBed.inject(NotificationService).toasts().map((toast) => toast.message);

  beforeEach(() => {
    vi.spyOn(window, 'scrollTo').mockImplementation(() => undefined);
    vi.spyOn(window, 'scroll').mockImplementation(() => undefined);
    modals = TestBed.inject(ModalService);
    data = { save: vi.fn(() => Promise.resolve({ ok: true } as FormSaveResult)), saved: [], edits: { count: 0 }, successMessage: 'Company saved' };
  });

  afterEach(async () => {
    modals.closeAll();
    await settle();
    vi.restoreAllMocks();
  });

  describe('wiring', () => {
    it('lets the fields it contains find their form: formControlName works inside it', async () => {
      data.initial = { name: 'Northwind', code: 'NWT' };
      open();
      await settle();

      expect(field('Name').value).toBe('Northwind');
      expect(field('Code').value).toBe('NWT');
    });

    it('tells the modal the form is changed once it is, so that closing asks first', async () => {
      const ref = open();
      await settle();
      expect(ref.dirty()).toBe(false);

      await type('Name', 'Northwind');

      expect(ref.dirty()).toBe(true);
    });

    it('does not count what the feature filled the form with as a change', async () => {
      data.initial = { name: 'Northwind' };
      const ref = open({ mode: 'edit' });
      await settle();

      expect(ref.dirty()).toBe(false);
    });

    it('sizes the modal from the fields it contains', async () => {
      open();
      await settle();

      expect((overlay().querySelector('.panel') as HTMLElement).dataset['size']).toBe('md');
    });

    it('puts focus in the first field', async () => {
      open();
      await settle();

      expect(document.activeElement).toBe(field('Name'));
    });
  });

  describe('Save', () => {
    it('touches every field and puts the focus on the first invalid one, instead of saving, when the form is invalid', async () => {
      open();
      await settle();

      await press('Save');

      expect(data.save).not.toHaveBeenCalled();
      expect(messages()).toEqual(['Name is required.', 'Code is required.']);
      expect(document.activeElement).toBe(field('Name'));
      expect(dialogs()).toHaveLength(1);
    });

    it('goes to the first invalid field in the order of the page, not the first field', async () => {
      open();
      await settle();
      await type('Name', 'Northwind');

      await press('Save');

      expect(document.activeElement).toBe(field('Code'));
    });

    it('calls save with the raw value of the form', async () => {
      data.initial = { country: 'AE' };
      open();
      await settle();
      await type('Name', 'Northwind');
      await type('Code', 'NWT');

      await press('Save');

      expect(data.save).toHaveBeenCalledWith({ name: 'Northwind', code: 'NWT', country: 'AE', active: false, notes: '' });
    });

    it('says what it does in the words it is given, when it is not saving: the button keeps its place and its way', async () => {
      data.saveLabel = 'Read files';
      open();
      await settle();
      await type('Name', 'Northwind');
      await type('Code', 'NWT');

      expect(footerButton('Save')).toBeUndefined();
      expect(footerButton('Cancel')).toBeTruthy();
      await press('Read files');

      expect(data.save).toHaveBeenCalledOnce();
    });

    it('says Save when it is given no other words', async () => {
      open();
      await settle();

      expect(footerButton('Save')).toBeTruthy();
    });

    it('is also done by Enter in a single-line field', async () => {
      open();
      await settle();
      await type('Name', 'Northwind');
      await type('Code', 'NWT');

      field('Code').dispatchEvent(new KeyboardEvent('keydown', { key: 'Enter', bubbles: true, cancelable: true }));
      await settle();

      expect(data.save).toHaveBeenCalledTimes(1);
    });

    it('is not done by Enter in a text area, which is a new line', async () => {
      open();
      await settle();
      await type('Name', 'Northwind');
      await type('Code', 'NWT');
      const event = new KeyboardEvent('keydown', { key: 'Enter', bubbles: true, cancelable: true });

      field('Notes').dispatchEvent(event);
      await settle();

      expect(event.defaultPrevented).toBe(false);
      expect(data.save).not.toHaveBeenCalled();
    });

    it('is done by Ctrl+Enter in a text area', async () => {
      open();
      await settle();
      await type('Name', 'Northwind');
      await type('Code', 'NWT');

      field('Notes').dispatchEvent(new KeyboardEvent('keydown', { key: 'Enter', ctrlKey: true, bubbles: true, cancelable: true }));
      await settle();

      expect(data.save).toHaveBeenCalledTimes(1);
    });

    it('is not done by Enter while a composition is under way', async () => {
      open();
      await settle();
      await type('Name', 'Northwind');
      await type('Code', 'NWT');

      field('Code').dispatchEvent(new KeyboardEvent('keydown', { key: 'Enter', isComposing: true, bubbles: true, cancelable: true }));
      await settle();

      expect(data.save).not.toHaveBeenCalled();
    });

    it('is busy while it saves: the modal refuses to close, the button shows it, and a second press does nothing', async () => {
      let finish!: (result: FormSaveResult) => void;
      data.save = vi.fn(() => new Promise<FormSaveResult>((resolve) => (finish = resolve)));
      const ref = open();
      await settle();
      await type('Name', 'Northwind');
      await type('Code', 'NWT');

      await press('Save');
      expect(ref.busy()).toBe(true);
      expect(footerButton('Save').getAttribute('aria-busy')).toBe('true');
      expect(overlay().querySelector('form')?.getAttribute('aria-busy')).toBe('true');

      await press('Save');
      field('Code').dispatchEvent(new KeyboardEvent('keydown', { key: 'Enter', bubbles: true, cancelable: true }));
      await settle();
      expect(data.save).toHaveBeenCalledTimes(1);
      expect(await ref.requestClose()).toBe(false);

      finish({ ok: true });
      await settle();
      expect(ref.busy()).toBe(false);
    });
  });

  describe('when it worked', () => {
    it('shows the toast, says so, and closes the modal with the saved value', async () => {
      data.save = vi.fn(() => Promise.resolve({ ok: true, value: { id: 7 } } as FormSaveResult));
      const ref = open();
      const closed = lastValueFrom(ref.closed);
      await settle();
      await type('Name', 'Northwind');
      await type('Code', 'NWT');

      await press('Save');

      expect(toasts()).toEqual(['Company saved']);
      expect(data.saved).toEqual([{ id: 7 }]);
      expect(await closed).toEqual({ id: 7 });
      await settle();
      expect(dialogs()).toHaveLength(0);
    });

    it('gives the form`s value when save returned none, so that closing is never mistaken for being dismissed', async () => {
      const ref = open();
      const closed = lastValueFrom(ref.closed);
      await settle();
      await type('Name', 'Northwind');
      await type('Code', 'NWT');

      await press('Save');

      expect(await closed).toEqual(expect.objectContaining({ name: 'Northwind', code: 'NWT' }));
    });

    it('shows no toast when it has nothing to say', async () => {
      data.successMessage = undefined;
      open();
      await settle();
      await type('Name', 'Northwind');
      await type('Code', 'NWT');

      await press('Save');

      expect(toasts()).toEqual([]);
    });
  });

  describe('when it did not', () => {
    it('puts each field error beside its field, in the words of the server, and the rest in an alert', async () => {
      data.save = vi.fn(() =>
        Promise.resolve<FormSaveResult>({
          ok: false,
          message: 'The company could not be saved.',
          fieldErrors: { Code: ['That code is taken.'], nothing: ['No such field.'] },
        }),
      );
      const ref = open();
      await settle();
      await type('Name', 'Northwind');
      await type('Code', 'NWT');

      await press('Save');

      expect(messages()).toEqual(['That code is taken.']);
      expect(alert()?.textContent).toContain('The company could not be saved.');
      expect(alert()?.textContent).toContain('No such field.');
      expect(alert()?.querySelector('[role="alert"]')).not.toBeNull();
      expect(document.activeElement).toBe(field('Code'));
      expect(dialogs()).toHaveLength(1);
      expect(ref.busy()).toBe(false);
      expect(toasts()).toEqual([]);
    });

    it('needs no alert when every message found its field', async () => {
      data.save = vi.fn(() => Promise.resolve<FormSaveResult>({ ok: false, fieldErrors: { code: ['That code is taken.'] } }));
      open();
      await settle();
      await type('Name', 'Northwind');
      await type('Code', 'NWT');

      await press('Save');

      expect(alert()).toBeNull();
      expect(messages()).toEqual(['That code is taken.']);
    });

    it('says what the feature said when it has only a message, and leaves the focus where it is', async () => {
      data.save = vi.fn(() => Promise.resolve<FormSaveResult>({ ok: false, message: 'The server is away.' }));
      open();
      await settle();
      await type('Name', 'Northwind');
      await type('Code', 'NWT');

      await press('Save');

      expect(alert()?.textContent).toContain('The server is away.');
      expect(messages()).toEqual([]);
    });

    it('says something when it was told nothing', async () => {
      data.save = vi.fn(() => Promise.resolve<FormSaveResult>({ ok: false }));
      open();
      await settle();
      await type('Name', 'Northwind');
      await type('Code', 'NWT');

      await press('Save');

      expect(alert()?.textContent).toContain(DEFAULT_UI_TEXT.saveFailed);
    });

    it('reports a save that threw, and tells the person it failed, instead of staying busy for ever', async () => {
      const handleError = vi.spyOn(TestBed.inject(ErrorHandler), 'handleError').mockImplementation(() => undefined);
      data.save = vi.fn(() => Promise.reject(new Error('boom')));
      const ref = open();
      await settle();
      await type('Name', 'Northwind');
      await type('Code', 'NWT');

      await press('Save');

      expect(handleError).toHaveBeenCalledWith(expect.objectContaining({ message: 'boom' }));
      expect(alert()?.textContent).toContain(DEFAULT_UI_TEXT.saveFailed);
      expect(ref.busy()).toBe(false);
    });

    it('lets the server`s message go when the field is changed, as for any error', async () => {
      data.save = vi.fn(() => Promise.resolve<FormSaveResult>({ ok: false, fieldErrors: { code: ['That code is taken.'] } }));
      open();
      await settle();
      await type('Name', 'Northwind');
      await type('Code', 'NWT');
      await press('Save');
      expect(messages()).toEqual(['That code is taken.']);

      await type('Code', 'NWT2');

      expect(messages()).toEqual([]);
    });

    it('asks the server again on the next Save, whatever it said last time, and drops the old alert', async () => {
      const answers: FormSaveResult[] = [{ ok: false, message: 'The server is away.', fieldErrors: { code: ['Taken.'] } }, { ok: true }];
      data.save = vi.fn(() => Promise.resolve(answers.shift() as FormSaveResult));
      const ref = open();
      const closed = lastValueFrom(ref.closed);
      await settle();
      await type('Name', 'Northwind');
      await type('Code', 'NWT');

      await press('Save');
      expect(alert()).not.toBeNull();

      await press('Save');

      expect(data.save).toHaveBeenCalledTimes(2);
      expect(await closed).toBeTruthy();
    });

    it('says when it is the way the fields go together that is wrong, which no field shows', async () => {
      data.groupCheck = true;
      open();
      await settle();
      await type('Name', 'NWT');
      await type('Code', 'NWT');

      await press('Save');

      expect(data.save).not.toHaveBeenCalled();
      expect(alert()?.textContent).toContain('The values do not match.');
    });
  });

  describe('Save and New', () => {
    it('is offered when a new record is created in a modal that asks for it, and only then', async () => {
      open({ saveAndNew: true });
      await settle();
      expect(footerButton('Save and New')).toBeDefined();
      modals.closeAll();
      await settle();

      open();
      await settle();
      expect(footerButton('Save and New')).toBeUndefined();
      modals.closeAll();
      await settle();

      open({ mode: 'edit', saveAndNew: true });
      await settle();
      expect(footerButton('Save and New')).toBeUndefined();
    });

    it('saves, empties the form except what was asked to be kept, and starts over without closing', async () => {
      data.keep = ['country'];
      data.initial = { country: 'AE' };
      const ref = open({ saveAndNew: true });
      const saved = vi.fn();
      ref.saved.subscribe(saved);
      await settle();
      await type('Name', 'Northwind');
      await type('Code', 'NWT');
      await type('Notes', 'A note');
      expect(ref.dirty()).toBe(true);

      await press('Save and New');

      expect(data.save).toHaveBeenCalledTimes(1);
      expect(toasts()).toEqual(['Company saved']);
      expect(saved).toHaveBeenCalledTimes(1);
      expect(dialogs()).toHaveLength(1);
      expect([field('Name').value, field('Code').value, field('Notes').value, field('Country').value]).toEqual(['', '', '', 'AE']);
      expect(ref.dirty()).toBe(false);
      expect(ref.busy()).toBe(false);
      expect(document.activeElement).toBe(field('Name'));
    });

    it('does not show the fields as wrong just because the form was submitted before it started over', async () => {
      open({ saveAndNew: true });
      await settle();
      await type('Name', 'Northwind');
      await type('Code', 'NWT');

      await press('Save and New');

      expect(messages()).toEqual([]);
      expect(field('Name').hasAttribute('aria-invalid')).toBe(false);
    });
  });

  describe('closing', () => {
    it('asks first when the form is changed, and closes at once when it is not', async () => {
      const ref = open();
      await settle();
      await press('Cancel');
      expect(dialogs()).toHaveLength(0);
      expect(ref.dirty()).toBe(false);

      open();
      await settle();
      await type('Name', 'Northwind');
      await press('Cancel');
      expect(overlay().querySelector('[role="alertdialog"]')).not.toBeNull();
    });
  });

  describe('in a modal that shows a record', () => {
    beforeEach(() => {
      data.initial = { name: 'Northwind', code: 'NWT', notes: 'Line one' };
    });

    it('shows every field read-only, and nothing to save', async () => {
      open({ mode: 'view', title: 'Northwind' });
      await settle();

      // The checkbox keeps its native input (read-only, not disabled); everything that is typed into is text.
      expect(overlay().querySelector('input:not([type="checkbox"]), textarea')).toBeNull();
      expect([...overlay().querySelectorAll('.value')].map((value) => value.textContent?.trim()).slice(0, 2)).toEqual(['Northwind', 'NWT']);
      expect(footerButton('Save')).toBeUndefined();
      expect(footerButton('Cancel')).toBeUndefined();
      expect(messages()).toEqual([]);
    });

    it('has Close, which closes it, and no Edit unless it is allowed', async () => {
      const ref = open({ mode: 'view' });
      const closed = lastValueFrom(ref.closed, { defaultValue: undefined });
      await settle();
      expect(footerButton('Edit')).toBeUndefined();

      await press('Close');
      await closed;

      expect(dialogs()).toHaveLength(0);
    });

    it('has Edit when it is allowed, which asks the feature to open the record for editing', async () => {
      data.canEdit = true;
      open({ mode: 'view' });
      await settle();

      await press('Edit');

      expect(data.edits.count).toBe(1);
    });

    it('is not busy, not dirty, and does not save on Enter', async () => {
      const ref = open({ mode: 'view' });
      await settle();

      overlay().querySelector('form')?.dispatchEvent(new KeyboardEvent('keydown', { key: 'Enter', bubbles: true, cancelable: true }));
      await settle();

      expect(data.save).not.toHaveBeenCalled();
      expect([ref.busy(), ref.dirty()]).toEqual([false, false]);
    });
  });

  describe('when there is nothing left to save', () => {
    const footerLabels = () => [...overlay().querySelectorAll('.footer button')].map((button) => (button.getAttribute('aria-label') ?? button.textContent)?.trim());
    /** As a person does it with the keyboard: the button has the focus when it is pressed. */
    const pressFocused = async (label: string) => {
      footerButton(label).focus();
      await press(label);
    };

    async function openCompleting(completed: boolean, mode: 'edit' | 'view' = 'edit') {
      const save = vi.fn(() => Promise.resolve({ ok: true } as FormSaveResult));
      modals.open<CompletingForm, unknown, { completed: boolean; save: typeof save }>(CompletingForm, { title: 'Year', mode, data: { completed, save } });
      await settle();
      return save;
    }

    it('has Close in the place of Cancel and Save, and no Edit: it is open for editing already', async () => {
      await openCompleting(true);

      expect(footerLabels()).toEqual(['Change again', 'Close']);
      await expectNoAxeViolations(overlay());

      await press('Close');
      await vi.waitFor(() => expect(dialogs()).toHaveLength(0));
    });

    it('does not save on Enter', async () => {
      const save = await openCompleting(true);

      overlay().querySelector('form')?.dispatchEvent(new KeyboardEvent('keydown', { key: 'Enter', bubbles: true, cancelable: true }));
      overlay().querySelector('form')?.dispatchEvent(new Event('submit', { bubbles: true, cancelable: true }));
      await settle();

      expect(save).not.toHaveBeenCalled();
    });

    it('keeps the keyboard in the modal when the button that was pressed goes: on Close, and in the first field when there is something to save again', async () => {
      await openCompleting(false);
      expect(footerLabels()).toEqual(['Complete', 'Cancel', 'Save']);

      await pressFocused('Complete');
      expect(footerLabels()).toEqual(['Change again', 'Close']);
      await vi.waitFor(() => expect(document.activeElement).toBe(footerButton('Close')));

      await pressFocused('Change again');
      expect(footerLabels()).toEqual(['Complete', 'Cancel', 'Save']);
      await vi.waitFor(() => expect(document.activeElement).toBe(field('Name')));
    });

    it('is as any other view in a view', async () => {
      await openCompleting(true, 'view');

      expect(footerLabels()).toEqual(['Change again', 'Edit', 'Close']);
    });
  });

  describe('with groups and arrays inside it', () => {
    it('lets the fields of nested groups and of lines find their form, and takes the server`s message to a line', async () => {
      const save = vi.fn((): Promise<FormSaveResult> => Promise.resolve({ ok: false, fieldErrors: { 'Lines[1].Quantity': ['Not in stock.'], 'supplier.name': ['Unknown supplier.'] } }));
      modals.open<LinesForm, unknown, { save: typeof save }>(LinesForm, { title: 'Create purchase order', mode: 'create', data: { save } });
      await settle();
      expect(field('Item 1').value).toBe('Pipe');
      expect(field('Quantity 2').value).toBe('5');

      await type('Supplier name', 'Acme');
      await press('Save');

      expect(save).toHaveBeenCalledWith({ supplier: { name: 'Acme' }, lines: [{ item: 'Pipe', quantity: '2' }, { item: 'Valve', quantity: '5' }] });
      expect(messages()).toEqual(['Unknown supplier.', 'Not in stock.']);
      expect(document.activeElement).toBe(field('Supplier name'));
    });
  });

  describe('the actions of the record itself', () => {
    const extra = () => overlay().querySelector('.footer .extra') as HTMLElement;
    const footerLabels = () => [...overlay().querySelectorAll('.footer button')].map((button) => (button.getAttribute('aria-label') ?? button.textContent)?.trim());

    function openWithActions(mode: 'create' | 'edit' | 'view', withActions = true) {
      const pressed: string[] = [];
      const save = vi.fn(() => Promise.resolve({ ok: true } as FormSaveResult));
      modals.open<ActionsForm, unknown, { withActions: boolean; pressed: string[]; save: typeof save }>(ActionsForm, { title: 'Year', mode, data: { withActions, pressed, save } });
      return { pressed, save };
    }

    it('go to the start of the footer, before Cancel and Save, and not into the body', async () => {
      openWithActions('edit');
      await settle();

      expect(footerLabels()).toEqual(['Open year', 'Lock year', 'Cancel', 'Save']);
      expect(overlay().querySelector('.body')?.textContent).not.toContain('Open year');
      expect([...extra().querySelectorAll('button')].map((button) => button.textContent?.trim())).toEqual(['Open year', 'Lock year']);
    });

    it('are in a view too, before Edit and Close', async () => {
      openWithActions('view');
      await settle();

      expect(footerLabels()).toEqual(['Open year', 'Lock year', 'Edit', 'Close']);
    });

    it('work as written: their handlers belong to the feature', async () => {
      const { pressed, save } = openWithActions('edit');
      await settle();

      footerButton('Lock year').click();
      footerButton('Open year').click();

      expect(pressed).toEqual(['lock', 'open']);
      expect(save).not.toHaveBeenCalled();
    });

    it('leave the footer as it was when there are none', async () => {
      openWithActions('edit', false);
      await settle();

      expect(footerLabels()).toEqual(['Cancel', 'Save']);
      expect(extra().children).toHaveLength(0);
    });

    it('are not a way past Save: pressing one does not submit the form', async () => {
      const { save } = openWithActions('edit');
      await settle();

      footerButton('Open year').click();
      await settle();

      expect(save).not.toHaveBeenCalled();
    });

    it('have no accessibility violations', async () => {
      openWithActions('edit');
      await settle();

      await expectNoAxeViolations(overlay());
    });
  });

  describe('Enter in a date', () => {
    it('saves, as Enter in any single-line field does', async () => {
      const { save } = openWithActions('edit');
      await settle();

      const date = overlay().querySelector('input[type="date"]') as HTMLInputElement;
      date.dispatchEvent(new KeyboardEvent('keydown', { key: 'Enter', bubbles: true, cancelable: true }));
      await settle();

      expect(save).toHaveBeenCalledWith({ name: 'Northwind', start: '2026-01-01' });
    });

    function openWithActions(mode: 'create' | 'edit' | 'view') {
      const save = vi.fn(() => Promise.resolve({ ok: true } as FormSaveResult));
      modals.open<ActionsForm, unknown, { withActions: boolean; pressed: string[]; save: typeof save }>(ActionsForm, { title: 'Year', mode, data: { withActions: false, pressed: [], save } });
      return { save };
    }
  });

  describe('accessibility', () => {
    it('has no violations to begin with, with a field wrong, or with the server`s alert', async () => {
      data.save = vi.fn(() => Promise.resolve<FormSaveResult>({ ok: false, message: 'The server is away.', fieldErrors: { code: ['Taken.'] } }));
      open();
      await settle();
      await expectNoAxeViolations(overlay());

      await press('Save');
      await expectNoAxeViolations(overlay());

      await type('Name', 'Northwind');
      await type('Code', 'NWT');
      await press('Save');
      await expectNoAxeViolations(overlay());
    });

    it('has no violations when it shows a record', async () => {
      data.initial = { name: 'Northwind', code: 'NWT' };
      data.canEdit = true;
      open({ mode: 'view' });
      await settle();

      await expectNoAxeViolations(overlay());
    });
  });
});
