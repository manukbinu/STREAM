import { Component, Type, signal } from '@angular/core';
import { TestBed } from '@angular/core/testing';
import { expectNoAxeViolations } from '../../../testing/axe';
import { PERMISSION_CHECKER } from '../permissions/permission';
import { ActionButton } from './action-button';
import { ACTION_PRESETS, type ActionName } from './action-presets';
import {
  ACTION_BUTTONS,
  AddButton,
  ApproveButton,
  BackButton,
  CancelButton,
  CloseButton,
  CloseOutButton,
  DeleteButton,
  EditButton,
  ExportButton,
  ImportButton,
  LockButton,
  OpenButton,
  PrintButton,
  RefreshButton,
  RejectButton,
  ReopenButton,
  ResetButton,
  RestoreButton,
  SaveAndNewButton,
  SaveButton,
  SearchButton,
} from './action-buttons';
import { FormActions } from './form-actions';

/** Every named button and the preset it stands for. */
const NAMED: readonly [Type<unknown>, string, Exclude<ActionName, 'logout'>][] = [
  [SaveButton, 'erp-save-button', 'save'],
  [SaveAndNewButton, 'erp-save-and-new-button', 'saveAndNew'],
  [CancelButton, 'erp-cancel-button', 'cancel'],
  [AddButton, 'erp-add-button', 'add'],
  [EditButton, 'erp-edit-button', 'edit'],
  [DeleteButton, 'erp-delete-button', 'delete'],
  [RestoreButton, 'erp-restore-button', 'restore'],
  [BackButton, 'erp-back-button', 'back'],
  [CloseButton, 'erp-close-button', 'close'],
  [ResetButton, 'erp-reset-button', 'reset'],
  [SearchButton, 'erp-search-button', 'search'],
  [RefreshButton, 'erp-refresh-button', 'refresh'],
  [ExportButton, 'erp-export-button', 'export'],
  [ImportButton, 'erp-import-button', 'import'],
  [PrintButton, 'erp-print-button', 'print'],
  [ApproveButton, 'erp-approve-button', 'approve'],
  [RejectButton, 'erp-reject-button', 'reject'],
  [OpenButton, 'erp-open-button', 'open'],
  [CloseOutButton, 'erp-close-out-button', 'closeOut'],
  [LockButton, 'erp-lock-button', 'lock'],
  [ReopenButton, 'erp-reopen-button', 'reopen'],
];

/** Every named button, once with its default label and once with its own words. Written out: a template cannot be built at run time. */
@Component({
  imports: [ACTION_BUTTONS],
  template: `
    <erp-save-button />
    <erp-save-and-new-button />
    <erp-cancel-button />
    <erp-add-button />
    <erp-edit-button />
    <erp-delete-button />
    <erp-restore-button />
    <erp-back-button />
    <erp-close-button />
    <erp-reset-button />
    <erp-search-button />
    <erp-refresh-button />
    <erp-export-button />
    <erp-import-button />
    <erp-print-button />
    <erp-approve-button />
    <erp-reject-button />
    <erp-open-button />
    <erp-close-out-button />
    <erp-lock-button />
    <erp-reopen-button />
  `,
})
class DefaultsHost {}

@Component({
  imports: [ACTION_BUTTONS],
  template: `
    <erp-save-button>Custom words</erp-save-button>
    <erp-save-and-new-button>Custom words</erp-save-and-new-button>
    <erp-cancel-button>Custom words</erp-cancel-button>
    <erp-add-button>Custom words</erp-add-button>
    <erp-edit-button>Custom words</erp-edit-button>
    <erp-delete-button>Custom words</erp-delete-button>
    <erp-restore-button>Custom words</erp-restore-button>
    <erp-back-button>Custom words</erp-back-button>
    <erp-close-button>Custom words</erp-close-button>
    <erp-reset-button>Custom words</erp-reset-button>
    <erp-search-button>Custom words</erp-search-button>
    <erp-refresh-button>Custom words</erp-refresh-button>
    <erp-export-button>Custom words</erp-export-button>
    <erp-import-button>Custom words</erp-import-button>
    <erp-print-button>Custom words</erp-print-button>
    <erp-approve-button>Custom words</erp-approve-button>
    <erp-reject-button>Custom words</erp-reject-button>
    <erp-open-button>Custom words</erp-open-button>
    <erp-close-out-button>Custom words</erp-close-out-button>
    <erp-lock-button>Custom words</erp-lock-button>
    <erp-reopen-button>Custom words</erp-reopen-button>
  `,
})
class CustomHost {}

@Component({
  imports: [ActionButton],
  template: `<erp-action-button [preset]="preset()" [loading]="loading()" [label]="label()" (action)="presses.update((n) => n + 1)" />`,
})
class GenericHost {
  readonly preset = signal<ActionName>('save');
  readonly loading = signal(false);
  readonly label = signal<string | undefined>(undefined);
  readonly presses = signal(0);
}

@Component({
  imports: [FormActions, CancelButton, SaveButton, DeleteButton],
  template: `
    <form (submit)="$event.preventDefault(); submits.update((n) => n + 1)">
      <erp-form-actions>
        <erp-cancel-button (action)="cancelled.update((n) => n + 1)" />
        <erp-delete-button permission="company.delete" label="Delete company Acme" />
        <erp-save-button [loading]="saving()">Save company</erp-save-button>
      </erp-form-actions>
    </form>
  `,
})
class FormHost {
  readonly saving = signal(false);
  readonly submits = signal(0);
  readonly cancelled = signal(0);
}

describe('the standard actions', () => {
  it('has a named button for every preset but logout, and nothing else', () => {
    expect(ACTION_BUTTONS).toHaveLength(NAMED.length);
    expect(NAMED.map(([, , name]) => name).sort()).toEqual(Object.keys(ACTION_PRESETS).filter((name) => name !== 'logout').sort());
    expect([...ACTION_BUTTONS].sort((a, b) => a.name.localeCompare(b.name))).toEqual(
      NAMED.map(([component]) => component).sort((a, b) => a.name.localeCompare(b.name)),
    );
  });

  it('has the four actions of the life cycle of a year or a period, raised and never filled, so that Save stays the one filled action', () => {
    const lifecycle = ['open', 'closeOut', 'lock', 'reopen'] as const;

    expect(lifecycle.map((name) => ACTION_PRESETS[name].variant)).toEqual(['secondary', 'secondary', 'secondary', 'secondary']);
    // The icon of an action is the icon of the status it leads to.
    expect(lifecycle.map((name) => ACTION_PRESETS[name].icon)).toEqual(['unlock', 'circle-check', 'lock', 'rotate-ccw']);
    // Closing a year is not the button that dismisses a modal.
    expect(ACTION_PRESETS.close).toMatchObject({ iconOnly: true, icon: 'x' });
    expect(ACTION_PRESETS.closeOut).not.toHaveProperty('iconOnly');
  });

  describe('erp-action-button', () => {
    function render(preset: ActionName) {
      const fixture = TestBed.createComponent(GenericHost);
      fixture.componentInstance.preset.set(preset);
      fixture.detectChanges();
      const element = fixture.nativeElement as HTMLElement;
      return { fixture, host: fixture.componentInstance, element, button: element.querySelector('button') as HTMLButtonElement };
    }

    it.each(Object.entries(ACTION_PRESETS) as [ActionName, (typeof ACTION_PRESETS)[ActionName]][])(
      '"%s" looks and behaves as its preset says',
      (name, preset) => {
        const { button } = render(name);

        expect(button.dataset['variant']).toBe(preset.variant);
        expect(button.type).toBe(preset.type);
        expect(button.querySelector('erp-icon')).not.toBeNull();
        if ('iconOnly' in preset) {
          expect(button.getAttribute('aria-label')).toBe(preset.label);
          expect(button.querySelector('.label')).toBeNull();
        } else {
          expect(button.textContent?.trim()).toBe(preset.label);
        }
      },
    );

    it('emits (action) once, only when usable', () => {
      const { fixture, host, button } = render('refresh');

      button.click();
      expect(host.presses()).toBe(1);

      host.loading.set(true);
      fixture.detectChanges();
      button.click();
      expect(host.presses()).toBe(1);
    });

    it('lets a screen give a repeated button a distinct accessible name', () => {
      const { fixture, host, button } = render('delete');
      host.label.set('Delete company Acme');
      fixture.detectChanges();

      expect(button.getAttribute('aria-label')).toBe('Delete company Acme');
    });

    it('follows its preset when that changes', () => {
      const { fixture, host, button } = render('save');
      expect(button.dataset['variant']).toBe('primary');

      host.preset.set('delete');
      fixture.detectChanges();

      expect(button.dataset['variant']).toBe('danger');
      expect(button.textContent?.trim()).toBe('Delete');
    });
  });

  describe.each(NAMED)('%s', (_component, selector, name) => {
    const preset = ACTION_PRESETS[name];
    const iconOnly = 'iconOnly' in preset;

    function buttonIn(host: Type<unknown>) {
      const fixture = TestBed.createComponent(host);
      fixture.detectChanges();
      return (fixture.nativeElement as HTMLElement).querySelector(`${selector} button`) as HTMLButtonElement;
    }

    it('is its preset', () => {
      const button = buttonIn(DefaultsHost);

      expect(button.dataset['variant']).toBe(preset.variant);
      expect(button.type).toBe(preset.type);
    });

    it('shows its default label, which its content replaces', () => {
      expect(buttonIn(DefaultsHost).textContent?.trim()).toBe(iconOnly ? '' : preset.label);
      if (!iconOnly) {
        expect(buttonIn(CustomHost).textContent?.trim()).toBe('Custom words');
      }
    });
  });

  it('every named button is accessible', async () => {
    const fixture = TestBed.createComponent(DefaultsHost);
    fixture.detectChanges();

    await expectNoAxeViolations(fixture.nativeElement);
  });

  describe('erp-form-actions', () => {
    function render() {
      TestBed.configureTestingModule({ providers: [{ provide: PERMISSION_CHECKER, useValue: { can: () => false } }] });
      const fixture = TestBed.createComponent(FormHost);
      fixture.detectChanges();
      const element = fixture.nativeElement as HTMLElement;
      return { fixture, host: fixture.componentInstance, element, buttons: () => [...element.querySelectorAll('button')] };
    }

    it('lays the buttons out in the order they are written, and leaves out what the user may not do', () => {
      const { buttons } = render();

      expect(buttons().map((button) => button.textContent?.trim())).toEqual(['Cancel', 'Save company']);
    });

    it('saves by submitting the form, cancels without touching it', () => {
      const { host, buttons } = render();
      const [cancel, save] = buttons();

      cancel.click();
      expect(host.cancelled()).toBe(1);
      expect(host.submits()).toBe(0);

      save.click();
      expect(host.submits()).toBe(1);
    });

    it('does not submit twice while saving', () => {
      const { fixture, host, buttons } = render();
      host.saving.set(true);
      fixture.detectChanges();

      buttons()[1].click();

      expect(host.submits()).toBe(0);
    });

    it('is accessible', async () => {
      const { element } = render();

      await expectNoAxeViolations(element);
    });
  });
});
