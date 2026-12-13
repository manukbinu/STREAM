// Pictures made by hand, for the specs of the screens that send one: the smallest file that has the header of a PNG of the size it is said to have. It is
// not meant to be drawn: a header is all the client reads (the server reads the rest, and is not here).

const u32be = (value: number) => [(value >>> 24) & 0xff, (value >>> 16) & 0xff, (value >>> 8) & 0xff, value & 0xff];
const ascii = (text: string) => [...text].map((character) => character.charCodeAt(0));

/** A PNG header of this size (and a little more, so that it is not nothing), as a file called `name`. */
export function pngFile(width: number, height: number, name = 'logo.png'): File {
  const bytes = Uint8Array.from([0x89, ...ascii('PNG'), 0x0d, 0x0a, 0x1a, 0x0a, ...u32be(13), ...ascii('IHDR'), ...u32be(width), ...u32be(height), 8, 6, 0, 0, 0, 0, 0, 0, 0, ...u32be(0), ...ascii('IEND')]);
  return new File([bytes as BlobPart], name, { type: 'image/png' });
}

/** A file that is not a picture, whatever its name says. */
export function textFile(name = 'logo.png'): File {
  return new File(['This is not a picture, though its name says it is.'], name, { type: 'image/png' });
}

/** Chooses a file in the file chooser inside `root`, as a person does: the chooser's files are set, and it says it changed. */
export function chooseFile(root: ParentNode, file: File, index = 0): void {
  const picker = root.querySelectorAll<HTMLInputElement>('input[type="file"]')[index];
  Object.defineProperty(picker, 'files', { configurable: true, value: [file] });
  picker.dispatchEvent(new Event('change', { bubbles: true }));
}

/** Chooses several files at once in the file chooser inside `root`, as a person does with the shift key held in the chooser. */
export function chooseFiles(root: ParentNode, files: readonly File[], index = 0): void {
  const picker = root.querySelectorAll<HTMLInputElement>('input[type="file"]')[index];
  Object.defineProperty(picker, 'files', { configurable: true, value: [...files] });
  picker.dispatchEvent(new Event('change', { bubbles: true }));
}

/** Drops files on the drop zone inside `root`, as a person does when they drag them from a folder. */
export function dropFiles(root: ParentNode, files: readonly File[]): void {
  const zone = root.querySelector<HTMLElement>('.zone') as HTMLElement;
  const event = new Event('drop', { bubbles: true, cancelable: true });
  Object.defineProperty(event, 'dataTransfer', { value: { files: [...files], types: ['Files'] } });
  zone.dispatchEvent(event);
}
