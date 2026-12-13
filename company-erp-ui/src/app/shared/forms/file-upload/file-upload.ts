import { Component, ElementRef, booleanAttribute, computed, input, numberAttribute, signal, viewChild } from '@angular/core';
import { Button } from '../../components/button/button';
import { IconButton } from '../../components/button/icon-button';
import { Icon } from '../../components/icon/icon';
import { fillText } from '../../data/format';
import { ErpControl } from '../control/erp-control';
import { FieldValue } from '../field/field-value';
import { FormField } from '../field/form-field';
import { formatBytes } from '../image-upload/image-info';

const TEN_MEGABYTES = 10 * 1024 * 1024;

const isList = (value: File | readonly File[]): value is readonly File[] => Array.isArray(value);

/** The same file again: a person who chooses what they already chose has changed nothing. */
const sameFile = (a: File, b: File): boolean => a.name === b.name && a.size === b.size && a.lastModified === b.lastModified;

/**
 * A file to attach: a button and a place to drop one, and the name and size of what was chosen.
 *
 * ```html
 * <erp-file-upload label="Attachment" accept=".pdf,.docx,.png" [maxBytes]="10485760" formControlName="file" />
 * <erp-file-upload label="Files" accept=".pdf,.xlsx" multiple [maxFiles]="2" formControlName="files" />
 * ```
 *
 * A form control whose value is **a `File`, or `null`**; with `multiple`, **a list of at most `maxFiles` files, or `null` when there are none**
 * (so `Validators.required` means "at least one"). It does no HTTP. It refuses at once a file that is empty, too heavy or whose name does not end the way
 * `accept` allows, and says why under the control; **the server has the last word**, since only it reads the bytes. For pictures use `erp-image-upload`,
 * which shows them.
 *
 * With `multiple`, several files can be chosen or dropped at once and one after another: each is looked at by itself (the ones that are right are
 * taken, and the first that is not is told), the same file twice is taken once, what is more than `maxFiles` is told and left out, and each file has a
 * button of its own that takes it away.
 */
@Component({
  selector: 'erp-file-upload',
  imports: [Button, FieldValue, FormField, Icon, IconButton],
  templateUrl: './file-upload.html',
  styleUrl: './file-upload.scss',
})
export class FileUpload extends ErpControl<File | readonly File[]> {
  /** The endings a file's name may have, as the browser's `accept` writes them: ".pdf,.docx". Anything when empty. */
  readonly accept = input('');
  readonly maxBytes = input(TEN_MEGABYTES);
  /** The name of a file that is already attached, shown while no other is chosen. */
  readonly currentName = input<string | null | undefined>(undefined);
  readonly busy = input(false, { transform: booleanAttribute });
  /** What the server said about the file, in its own words, when it was not taken. */
  readonly error = input<string | null | undefined>(undefined);
  /** Takes several files, up to `maxFiles`: the value is then a list. */
  readonly multiple = input(false, { transform: booleanAttribute });
  readonly maxFiles = input(2, { transform: (value: unknown) => Math.max(1, numberAttribute(value, 2)) });

  private readonly picker = viewChild<ElementRef<HTMLInputElement>>('picker');
  private readonly rejection = signal<string | null>(null);
  protected readonly dragging = signal(false);
  protected readonly announcement = signal('');
  protected override readonly modalWeight = 2;

  /** The files that are chosen, whichever way the control holds them. */
  protected readonly chosen = computed<readonly File[]>(() => {
    const value = this.value();
    return value === null ? [] : isList(value) ? value : [value];
  });
  protected readonly name = computed(() => this.chosen()[0]?.name ?? this.currentName() ?? null);
  protected readonly weight = computed(() => {
    const file = this.chosen()[0];
    return file === undefined ? '' : formatBytes(file.size);
  });
  /** What a read-only control shows: the name of what was chosen, or the names of all of it. */
  protected readonly names = computed(() => (this.multiple() ? this.chosen().map((file) => file.name).join(', ') : (this.name() ?? '')));
  protected readonly full = computed(() => this.multiple() && this.chosen().length >= this.maxFiles());
  protected readonly accepts = computed(() =>
    this.multiple()
      ? fillText(this.text.fileUploadAcceptsMany, { count: this.maxFiles(), size: formatBytes(this.maxBytes()) })
      : fillText(this.text.fileUploadAccepts, { size: formatBytes(this.maxBytes()) }),
  );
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

  override writeValue(value: File | readonly File[] | null): void {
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
    const picked = [...(input.files ?? [])];
    // So that choosing the same file again, after it was removed, is a change.
    input.value = '';
    this.receive(picked);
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
    this.receive([...(event.dataTransfer?.files ?? [])]);
  }

  /** Takes the file away, or, with `multiple`, the one that was named. */
  protected remove(file?: File): void {
    if (this.unusable()) {
      return;
    }

    this.rejection.set(null);
    const left = file === undefined ? [] : this.chosen().filter((candidate) => candidate !== file);
    this.commit(this.multiple() && left.length > 0 ? left : null);
    this.announcement.set(this.text.fileUploadRemoved);
    this.touch();
  }

  protected formatSize(file: File): string {
    return formatBytes(file.size);
  }

  protected removeLabel(file: File): string {
    return fillText(this.text.fileUploadRemoveNamed, { name: file.name });
  }

  private receive(files: readonly File[]): void {
    if (this.multiple()) {
      this.takeMany(files);
    } else {
      this.take(files[0]);
    }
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

  /** The files that are right are taken; the first that is not is told, and so is what there is no room for. */
  private takeMany(files: readonly File[]): void {
    if (files.length === 0) {
      return;
    }

    this.touch();
    const kept = [...this.chosen()];
    const added: File[] = [];
    let problem: string | null = null;
    for (const file of files) {
      if (kept.some((held) => sameFile(held, file))) {
        continue;
      }

      const wrong = this.problemWith(file);
      if (wrong !== null) {
        problem ??= wrong;
      } else if (kept.length >= this.maxFiles()) {
        problem ??= fillText(this.text.fileUploadTooMany, { max: this.maxFiles() });
        break;
      } else {
        kept.push(file);
        added.push(file);
      }
    }

    this.rejection.set(problem);
    if (added.length > 0) {
      this.commit(kept);
      this.announcement.set(fillText(this.text.fileUploadAdded, { name: added.map((file) => file.name).join(', ') }));
    }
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
