import { Component, signal } from '@angular/core';
import { TestBed } from '@angular/core/testing';
import { FormControl, FormGroup, ReactiveFormsModule, Validators } from '@angular/forms';
import { afterEach, vi } from 'vitest';
import { buttonByName, fieldByLabel, typeInto } from '../../../../testing/dom';
import { ModalService } from '../../modal/modal-service';
import { Tab, TabContent } from '../../navigation/tabs/tab';
import { Tabs } from '../../navigation/tabs/tabs';
import { TextInput } from '../text-input/text-input';
import { FormModal } from './form-modal';
import type { FormSaveResult } from './form-save-result';

const save = vi.fn<() => Promise<FormSaveResult>>();

@Component({
  imports: [ReactiveFormsModule, FormModal, Tabs, Tab, TabContent, TextInput],
  template: `
    <erp-form-modal [form]="form" [save]="save">
      <erp-tabs label="Sections" [(selected)]="tab" eager [formGroup]="form">
        <erp-tab id="first" label="First">
          <ng-template erpTabContent>
            <ng-container [formGroup]="form"><erp-text-input label="Name" formControlName="name" /></ng-container>
          </ng-template>
        </erp-tab>
        <erp-tab id="second" label="Second">
          <ng-template erpTabContent>
            <ng-container [formGroup]="form"><erp-text-input label="Code" formControlName="code" /></ng-container>
          </ng-template>
        </erp-tab>
      </erp-tabs>
    </erp-form-modal>
  `,
})
class TabbedForm {
  readonly tab = signal<string | null>('first');
  readonly form = new FormGroup({ name: new FormControl('Ada'), code: new FormControl('', Validators.required) });
  readonly save = save;
}

describe('a form with tabs', () => {
  const dialog = () => document.querySelector('[role="dialog"]') as HTMLElement;
  const selected = () => dialog().querySelector('[role="tab"][aria-selected="true"]')?.textContent?.trim();

  afterEach(() => {
    TestBed.inject(ModalService).closeAll();
    save.mockReset();
  });

  async function open() {
    TestBed.inject(ModalService).open(TabbedForm, { title: 'Record', mode: 'create' });
    await vi.waitFor(() => expect(dialog()?.querySelector('form')).toBeTruthy());
  }

  it('shows the tab that holds the wrong field, and puts the focus in it, when Save finds it', async () => {
    await open();
    expect(selected()).toContain('First');

    buttonByName(dialog(), 'Save').click();

    await vi.waitFor(() => expect(selected()).toContain('Second'));
    expect(document.activeElement).toBe(fieldByLabel(dialog(), 'Code'));
    expect(save).not.toHaveBeenCalled();
  });

  it('does the same for what the server says about a field', async () => {
    save.mockResolvedValue({ ok: false, fieldErrors: { code: ['Already used.'] } });
    await open();
    typeInto(fieldByLabel(dialog(), 'Code'), 'A1');

    buttonByName(dialog(), 'Save').click();

    await vi.waitFor(() => expect(selected()).toContain('Second'));
    expect(document.activeElement).toBe(fieldByLabel(dialog(), 'Code'));
  });
});
