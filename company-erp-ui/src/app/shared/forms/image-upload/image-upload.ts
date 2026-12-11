import { Component, DestroyRef, ElementRef, booleanAttribute, computed, effect, inject, input, numberAttribute, output, signal, untracked, viewChild } from '@angular/core';
import type { AbstractControl, ValidationErrors, ValidatorFn } from '@angular/forms';
import { Button } from '../../components/button/button';
import { Icon } from '../../components/icon/icon';
import { Spinner } from '../../components/spinner/spinner';
import { fillText } from '../../data/format';
import { ErpControl } from '../control/erp-control';
import { FieldValue } from '../field/field-value';
import { FormField } from '../field/form-field';
import { VALIDATION_MESSAGES, describeErrors } from '../validation/validation-messages';
import { IMAGE_ACCEPT, checkImage, formatBytes, type ImageInfo, type ImageProblem } from './image-info';

/** A limit from a template that is not a positive whole number is no limit. */
const asLimit = (value: unknown): number | null => {
  const limit = numberAttribute(value, Number.NaN);
  return Number.isFinite(limit) && limit > 0 ? Math.floor(limit) : null;
};

/**
 * A picture to upload: a button and a place to drop one, a preview, the name and the size of what was chosen, and a way to change or remove it.
 *
 * ```html
 * <erp-image-upload label="Logo" [maxBytes]="1048576" [maxWidth]="1024" [maxHeight]="1024" [busy]="uploading()" [error]="serverMessage()" formControlName="logo" />
 * <erp-image-upload ariaLabel="Background" [maxBytes]="4194304" [currentUrl]="url()" (removed)="clear()" [(value)]="file" />
 * <erp-image-upload variant="tile" ariaLabel="Picture" [maxBytes]="5242880" formControlName="picture" />
 * ```
 *
 * `variant="tile"` is a small upright box with the buttons under the picture, for the picture of one record beside its form. It does not
 * show the file's name.
 *
 * It is a form control on `ErpControl`, and what it holds is **a `File`, or `null`**. It does no HTTP: the screen that has the file sends it, and says what
 * it is doing (`busy`) and what the server said (`error`).
 *
 *  - **What it takes.** A PNG, a JPEG or a WebP, whatever the file is called and whatever the browser says it is: the type is read from the first bytes. It is
 *    checked at once, so that a person is told in a moment (`maxBytes`, and `maxWidth` and `maxHeight` in pixels, read from the header, which the picture
 *    itself is never decoded for). **The server has the last word**: this is only the fast answer.
 *  - **A file that is not taken** never becomes the value: the picture that was there stays, and the reason is said under the control, in words, and makes the
 *    form invalid (the error `image`) until a good one is chosen or the picture is removed.
 *  - **Choosing.** The button opens the file chooser; a file dropped on the zone is the same as one chosen. More than one dropped: the first is taken, and it is said.
 *    The zone is only a convenience for the pointer: everything it does, the button does, with the keyboard.
 *  - **A picture that is already in use** (`currentUrl`, and `currentName`) is shown as the file would be, and Replace and Remove are there. Removing it says
 *    `(removed)`, which is the screen's to act on: the control itself holds no file. The value is `null` again once the screen has uploaded the new one.
 *  - **Busy** shows a spinner over the picture and switches the buttons off; it says so to a screen reader.
 */
@Component({
  selector: 'erp-image-upload',
  imports: [Button, FieldValue, FormField, Icon, Spinner],
  templateUrl: './image-upload.html',
  styleUrl: './image-upload.scss',
})
export class ImageUpload extends ErpControl<File> {
  private readonly validationMessages = inject(VALIDATION_MESSAGES);

  /** `zone` is the wide place to drop a picture; `tile` is a small box for the picture of a record. */
  readonly variant = input<'zone' | 'tile'>('zone');
  /** The most a file may weigh, in bytes (default 1 MB). */
  readonly maxBytes = input(1_048_576, { transform: (value: unknown) => asLimit(value) ?? 1_048_576 });
  /** The most pixels wide and high a picture may be; no limit unless given. */
  readonly maxWidth = input<number | null, unknown>(null, { transform: asLimit });
  readonly maxHeight = input<number | null, unknown>(null, { transform: asLimit });
  /** The picture is being sent: a spinner, and the buttons are off. */
  readonly busy = input(false, { transform: booleanAttribute });
  /** What the server said about the picture, in its own words, when it was not taken. */
  readonly error = input<string | null | undefined>(undefined);
  /** The address of a picture that is already in use, shown while there is no file. */
  readonly currentUrl = input<string | null | undefined>(undefined);
  /** What that picture is called, if it has a name worth showing. */
  readonly currentName = input<string | null | undefined>(undefined);

  /** The person took the picture away (the one in use, or the one they had chosen). */
  readonly removed = output<void>();

  private readonly picker = viewChild.required<ElementRef<HTMLInputElement>>('picker');

  /** Why the last file was not taken, in words, until another is. */
  private readonly rejection = signal<string | null>(null);
  /** What the file that was chosen measures, when it was checked here. */
  private readonly measured = signal<ImageInfo | null>(null);
  private readonly objectUrl = signal<string | null>(null);
  protected readonly dragging = signal(false);
  /** Said to a screen reader, politely, when a picture is taken, and when it is taken away. */
  protected readonly announcement = signal('');
  /** The attached check on the form's control, and which choice is the latest (a slow one that was overtaken is not heard). */
  private attached: AbstractControl | null = null;
  private latest = 0;

  protected readonly accept = IMAGE_ACCEPT;
  protected override readonly modalWeight = 2;

  protected readonly picture = computed(() => {
    const file = this.value();
    if (file !== null) {
      return { url: this.objectUrl(), alt: fillText(this.text.imageUploadPreview, { name: file.name }) };
    }
    const url = this.currentUrl();
    return url ? { url, alt: this.text.imageUploadCurrent } : null;
  });
  protected readonly name = computed(() => this.value()?.name ?? (this.currentUrl() ? (this.currentName() ?? null) : null));
  protected readonly details = computed(() => {
    const file = this.value();
    const info = this.measured();
    return file === null ? '' : info === null ? formatBytes(file.size) : `${info.width} × ${info.height} px · ${formatBytes(file.size)}`;
  });
  protected readonly accepts = computed(() =>
    this.maxWidth() === null && this.maxHeight() === null
      ? fillText(this.text.imageUploadAccepts, { size: formatBytes(this.maxBytes()) })
      : fillText(this.text.imageUploadAcceptsPixels, {
          size: formatBytes(this.maxBytes()),
          width: this.maxWidth() ?? this.maxHeight() ?? 0,
          height: this.maxHeight() ?? this.maxWidth() ?? 0,
        }),
  );

  /** Whatever is on the page to look at, or to take away. */
  protected readonly hasPicture = computed(() => this.picture() !== null);
  protected readonly unusable = computed(() => this.isDisabled() || this.busy());

  /** The words under the control: what the form says is wrong (the file that was not taken is among it), and what the server said. */
  protected readonly messages = computed<readonly string[]>(() => {
    if (this.isReadonly()) {
      return [];
    }

    const rejection = this.rejection();
    const own =
      this.ngControl !== null
        ? this.errorMessages()
        : rejection === null
          ? []
          : describeErrors({ image: rejection }, this.validationMessages, { label: this.label() ?? this.ariaLabel() });
    const server = this.error();
    return server ? [...own, server] : own;
  });
  protected readonly invalidState = computed(() => this.messages().length > 0);
  protected readonly describedByIds = computed(() => (this.messages().length > 0 ? this.messageId : this.hint() ? this.hintId : null));

  /** What this control asks of the form control it is bound to: that what is shown is a picture that was taken. */
  private readonly check: ValidatorFn = (): ValidationErrors | null => {
    const rejection = this.rejection();
    return rejection === null ? null : { image: rejection };
  };

  constructor() {
    super();

    // A preview of the file that is chosen: an address made for it, and let go of when it is no more shown. Where one cannot be made (a value that is not a
    // file, an environment with no such thing) there is no preview, and nothing else is lost.
    effect((onCleanup) => {
      const file = this.value();
      let url: string | null;
      try {
        url = file === null ? null : URL.createObjectURL(file);
      } catch {
        url = null;
      }

      this.objectUrl.set(url);
      if (url !== null) {
        const made = url;
        onCleanup(() => URL.revokeObjectURL(made));
      }
    });

    inject(DestroyRef).onDestroy(() => {
      this.latest++;
      if (this.attached !== null) {
        this.attached.removeValidators(this.check);
        this.attached.updateValueAndValidity({ emitEvent: false });
      }
    });
  }

  /** Puts the check on the form control the first time it is there (the form directive wires it after the constructor), and again if it is another one. */
  override ngAfterContentChecked(): void {
    super.ngAfterContentChecked();

    const control = this.ngControl?.control ?? null;
    if (control !== this.attached) {
      this.attached?.removeValidators(this.check);
      this.attached = control;
      control?.addValidators(this.check);
      control?.updateValueAndValidity();
    }
  }

  /** The form sets the file (or empties it, as a reset does): whatever was said about the last one goes with it. */
  override writeValue(value: File | null): void {
    this.latest++;
    this.rejection.set(null);
    this.measured.set(null);
    this.announcement.set('');
    super.writeValue(value);
  }

  /** The button that is first for the keyboard, which is where a form puts the focus when it says this field is wrong. */
  protected override focusTarget(): HTMLElement | null {
    return this.host.nativeElement.querySelector<HTMLElement>('button');
  }

  protected choose(): void {
    if (!this.unusable() && !this.isReadonly()) {
      this.picker().nativeElement.click();
    }
  }

  protected onPicked(event: Event): void {
    const input = event.target as HTMLInputElement;
    const files = [...(input.files ?? [])];
    // So that choosing the same file again, after it was removed, is a change.
    input.value = '';
    void this.take(files);
  }

  protected onDragOver(event: DragEvent): void {
    if (this.unusable() || this.isReadonly() || !event.dataTransfer?.types.includes('Files')) {
      return;
    }

    // Without this the browser opens the picture in the tab instead of handing it over.
    event.preventDefault();
    event.dataTransfer.dropEffect = 'copy';
    this.dragging.set(true);
  }

  protected onDragLeave(event: DragEvent): void {
    // Moving between the parts of the zone leaves one and enters another: only leaving the zone is leaving.
    if (!(event.currentTarget as HTMLElement).contains(event.relatedTarget as Node | null)) {
      this.dragging.set(false);
    }
  }

  protected onDrop(event: DragEvent): void {
    if (this.unusable() || this.isReadonly()) {
      return;
    }

    event.preventDefault();
    this.dragging.set(false);
    void this.take([...(event.dataTransfer?.files ?? [])]);
  }

  protected remove(): void {
    if (this.unusable() || this.isReadonly()) {
      return;
    }

    this.latest++;
    const was = this.rejection();
    this.rejection.set(null);
    this.measured.set(null);
    if (this.value() !== null) {
      this.commit(null);
    }
    this.revalidate(was !== null);
    this.announcement.set(this.text.imageUploadRemoved);
    this.removed.emit();
    this.touch();
  }

  /** Checks the first of the files and, if it will do, makes it the value; if not, says why and leaves what was there. */
  private async take(files: readonly File[]): Promise<void> {
    const [file] = files;
    if (file === undefined || this.unusable() || this.isReadonly()) {
      return;
    }

    const attempt = ++this.latest;
    const result = await checkImage(file, { maxBytes: this.maxBytes(), maxWidth: this.maxWidth(), maxHeight: this.maxHeight() });
    if (attempt !== this.latest) {
      return;
    }

    // The field says what is wrong with it as soon as there is something: a person who has just chosen a file has been here.
    this.touch();
    const was = this.rejection() !== null;
    if (!result.ok) {
      this.rejection.set(this.describe(file, result.problem, result.info));
      this.revalidate(true);
      return;
    }

    this.rejection.set(null);
    this.measured.set(result.info);
    this.commit(file);
    this.revalidate(was);
    const added = fillText(this.text.imageUploadAdded, { name: file.name, size: formatBytes(file.size) });
    this.announcement.set(files.length > 1 ? `${added} ${this.text.imageUploadOnlyOne}` : added);
  }

  /** The words for a file that was not taken. */
  private describe(file: File, problem: ImageProblem, info: ImageInfo | undefined): string {
    const name = file.name;
    switch (problem) {
      case 'empty':
        return fillText(this.text.imageUploadEmpty, { name });
      case 'type':
        return fillText(this.text.imageUploadWrongType, { name });
      case 'heavy':
        return fillText(this.text.imageUploadTooHeavy, { name, size: formatBytes(file.size), max: formatBytes(this.maxBytes()) });
      case 'large':
        return fillText(this.text.imageUploadTooLarge, {
          name,
          width: info?.width ?? 0,
          height: info?.height ?? 0,
          maxWidth: this.maxWidth() ?? '–',
          maxHeight: this.maxHeight() ?? '–',
        });
      default:
        return fillText(this.text.imageUploadUnreadable, { name });
    }
  }

  /** The form control is asked again whether the picture shown is one that was taken, when that has changed. */
  private revalidate(changed: boolean): void {
    if (changed) {
      untracked(() => this.attached?.updateValueAndValidity());
    }
  }
}
