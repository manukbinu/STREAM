import { Component, ElementRef, booleanAttribute, computed, input, signal, viewChild } from '@angular/core';
import { Button } from '../../components/button/button';
import { Icon } from '../../components/icon/icon';
import { fillText } from '../../data/format';
import { ErpControl } from '../control/erp-control';
import { FieldValue } from '../field/field-value';
import { FormField } from '../field/form-field';
import { formatBytes } from '../image-upload/image-info';

const TEN_MEGABYTES = 10 * 1024 * 1024;

/**
 * A file to attach: a button and a place to drop one, and the name and size of what was chosen.
 *
 * ```html
 * <erp-file-upload label="Attachment" accept=".pdf,.docx,.png" [maxBytes]="10485760" formControlName="file" />
 * ```
 *
 * A form control whose value is **a `File`, or `null`**. It does no HTTP. It refuses at once a file that is empty, too heavy or whose name
 * does not end the way `accept` allows, and says why under the control; **the server has the last word**, since only it reads the bytes.
 * For pictures use `erp-image-upload`, which shows them.
 */
@Component({
  selector: 'erp-file-upload',
  imports: [Button, FieldValue, FormField, Icon],
  templateUrl: './file-upload.html',
  styleUrl: './file-upload.scss',
})
export class FileUpload extends ErpControl<File> {
  /** The endings a file's name may have, as the browser's `accept` writes them: ".pdf,.docx". Anything when empty. */
  readonly accept = input('');
  readonly maxBytes = input(TEN_MEGABYTES);
  /** The name of a file that is already attached, shown while no other is chosen. */
  readonly currentName = input<string | null | undefined>(undefined);
  readonly busy = input(false, { transform: booleanAttribute });
  /** What the server said about the file, in its own words, when it was not taken. */
  readonly error = input<string | null | undefined>(undefined);

  private readonly picker = viewChild<ElementRef<HTMLInputElement>>('picker');
  private readonly rejection = signal<string | null>(null);
  protected readonly dragging = signal(false);
  protected readonly announcement = signal('');
  protected override readonly modalWeight = 2;

  protected readonly name = computed(() => this.value()?.name ?? this.currentName() ?? null);
  protected readonly weight = computed(() => {
    const file = this.value();
    return file === null ? '' : formatBytes(file.size);
  });
  protected readonly accepts = computed(() => fillText(this.text.fileUploadAccepts, { size: formatBytes(this.maxBytes()) }));
  protected readonly unusable = computed(() => this.isDisabled() || this.busy());

  protected readonly messages = computed<readonly string[]>(() => {
    if (this.isReadonly()) {
      return [];
    }

    // Why the last file was not taken says more than "this field is required" does.
    const rejection = this.rejection();
    const own = rejection === null ? this.errorMessages() : [rejection];
    const server = this.error();
    return server ? [...own, server] : own;
  });

  override writeValue(value: File | null): void {
    this.rejection.set(null);
    this.announcement.set('');
    super.writeValue(value);
  }

  protected override focusTarget(): HTMLElement | null {
    return this.host.nativeElement.querySelector<HTMLElement>('button');
  }

  protected choose(): void {
    if (!this.unusable()) {
      this.picker()?.nativeElement.click();
    }
  }

  protected onPicked(event: Event): void {
    const input = event.target as HTMLInputElement;
    const file = input.files?.[0];
    // So that choosing the same file again, after it was removed, is a change.
    input.value = '';
    this.take(file);
  }

  protected onDragOver(event: DragEvent): void {
    if (this.unusable() || !event.dataTransfer?.types.includes('Files')) {
      return;
    }

    event.preventDefault();
    this.dragging.set(true);
  }

  protected onDragLeave(event: DragEvent): void {
    // Moving between the parts of the well leaves one and enters another: only leaving the well is leaving.
    if (!(event.currentTarget as HTMLElement).contains(event.relatedTarget as Node | null)) {
      this.dragging.set(false);
    }
  }

  protected onDrop(event: DragEvent): void {
    if (this.unusable()) {
      return;
    }

    event.preventDefault();
    this.dragging.set(false);
    this.take(event.dataTransfer?.files[0]);
  }

  protected remove(): void {
    if (this.unusable()) {
      return;
    }

    this.rejection.set(null);
    this.commit(null);
    this.announcement.set(this.text.fileUploadRemoved);
    this.touch();
  }

  private take(file: File | undefined): void {
    if (file === undefined) {
      return;
    }

    this.touch();
    const problem = this.problemWith(file);
    if (problem !== null) {
      this.rejection.set(problem);
      return;
    }

    this.rejection.set(null);
    this.commit(file);
    this.announcement.set(fillText(this.text.fileUploadAdded, { name: file.name }));
  }

  private problemWith(file: File): string | null {
    const endings = this.accept()
      .split(',')
      .map((ending) => ending.trim().toLowerCase())
      .filter((ending) => ending !== '');
    if (endings.length > 0 && !endings.some((ending) => file.name.toLowerCase().endsWith(ending))) {
      return fillText(this.text.fileUploadWrongType, { name: file.name });
    }

    if (file.size === 0) {
      return fillText(this.text.fileUploadEmpty, { name: file.name });
    }

    return file.size > this.maxBytes() ? fillText(this.text.fileUploadTooHeavy, { name: file.name, max: formatBytes(this.maxBytes()) }) : null;
  }
}
