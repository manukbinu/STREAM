import { Component, DestroyRef, ElementRef, inject } from '@angular/core';
import {
  Button,
  CancelButton,
  EditButton,
  FormActions,
  ModalFooter,
  ModalMinSize,
  ModalService,
  ModalWeight,
  SaveAndNewButton,
  SaveButton,
  Skeleton,
  injectModal,
} from '@erp/ui';

/** One field of a demonstration form. */
export interface DemoField {
  readonly id: string;
  readonly label: string;
  /** A tall control (a text area): it weighs 2 when the modal works out its size. */
  readonly tall?: boolean;
  /** The group it sits in; a form with groups shows a heading over each. */
  readonly group?: string;
}

export interface DemoFormData {
  readonly fields: readonly DemoField[];
  /** What a record already holds, for edit and view. */
  readonly values?: Readonly<Record<string, string>>;
  /** A table of lines, which needs room: the content asks for the extra large size. */
  readonly lines?: boolean;
  /** Offers to open a second modal from inside this one. */
  readonly nested?: boolean;
}

const LABELS = [
  'Company name',
  'Code',
  'Country',
  'Currency',
  'Email',
  'Phone',
  'Tax number',
  'Address line 1',
  'Address line 2',
  'City',
  'Postal code',
  'Fiscal year start',
  'Contact person',
  'Website',
  'Registration number',
  'Industry',
];

/** `count` plausible fields; with `groups`, in sections of the given names; `tall` of them are text areas. */
export function demoFields(count: number, options: { groups?: readonly string[]; tall?: number } = {}): DemoField[] {
  const { groups, tall = 0 } = options;
  return Array.from({ length: count }, (_, index) => {
    const isTall = index >= count - tall;
    return {
      id: `field-${index}`,
      label: isTall ? 'Notes' : (LABELS[index % LABELS.length] + (index >= LABELS.length ? ` ${Math.floor(index / LABELS.length) + 1}` : '')),
      tall: isTall,
      group: groups ? groups[Math.min(Math.floor((index * groups.length) / count), groups.length - 1)] : undefined,
    };
  });
}

interface Group {
  readonly title: string | undefined;
  readonly fields: readonly DemoField[];
}

let nextId = 0;

/**
 * The content of the modal demonstrations in the UI kit: a form drawn as a wireframe, because the real form controls arrive in
 * Stage 4. It is everything the real thing will be as far as the modal is concerned: its fields say what they weigh (so the size
 * can be picked from them), typing marks it as changed (so closing asks first), saving makes it busy and then closes it with a
 * result, and its footer is registered with the modal.
 *
 * The "fields" are editable regions, not native inputs: a feature may not write a native input, and until the shared form controls
 * exist there is nothing else to type into.
 */
@Component({
  selector: 'erp-demo-form',
  imports: [Button, CancelButton, EditButton, FormActions, ModalFooter, ModalMinSize, ModalWeight, SaveAndNewButton, SaveButton, Skeleton],
  templateUrl: './demo-form.html',
  styleUrl: './demo-form.scss',
})
export class DemoForm {
  private readonly host = inject<ElementRef<HTMLElement>>(ElementRef);
  private readonly modals = inject(ModalService);
  private readonly destroyRef = inject(DestroyRef);
  private readonly id = `erp-demo-${nextId++}`;

  protected readonly modal = injectModal<DemoFormData, string>();
  protected readonly data = this.modal.data;
  protected readonly values = this.data.values ?? {};
  protected readonly readonly = this.modal.mode === 'view';
  protected readonly lines = [64, 48, 72, 56];

  protected readonly groups: readonly Group[] = (() => {
    const result: { title: string | undefined; fields: DemoField[] }[] = [];
    for (const field of this.data.fields) {
      const last = result.at(-1);
      if (last && last.title === field.group) {
        last.fields.push(field);
      } else {
        result.push({ title: field.group, fields: [field] });
      }
    }
    return result;
  })();

  protected labelId(field: DemoField): string {
    return `${this.id}-${field.id}-label`;
  }

  /** What a form does on Save: it is busy for a moment, then it either closes with the result or, for Save and New, starts over. */
  protected save(andNew: boolean): void {
    this.modal.setBusy(true);
    const timer = setTimeout(() => {
      this.modal.setBusy(false);
      this.modal.setDirty(false);
      this.modal.notifySaved('saved');

      if (!andNew) {
        this.modal.close('saved');
        return;
      }

      const wells = this.host.nativeElement.querySelectorAll<HTMLElement>('.well');
      wells.forEach((well) => (well.textContent = ''));
      wells.item(0)?.focus();
    }, 800);
    this.destroyRef.onDestroy(() => clearTimeout(timer));
  }

  protected edit(): void {
    this.modal.close('edit');
  }

  protected openNested(): void {
    this.modals.open(DemoForm, {
      title: 'Add supplier category',
      description: 'Opened from inside another form: it dims the first and does not blur again.',
      data: { fields: demoFields(3) } satisfies DemoFormData,
      saveAndNew: false,
    });
  }
}
