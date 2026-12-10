// What the image upload can know about a file without sending it anywhere: what kind of picture it is (by its first bytes, never by its name or the type the
// browser declared), and how many pixels it has (from its header). The server reads the same things and has the last word; this is only so that a person is
// told at once. Pure (erasable TypeScript, no DOM), so it is tested with files made by hand.

export type ImageFormat = 'png' | 'jpeg' | 'webp';

export interface ImageInfo {
  readonly format: ImageFormat;
  readonly width: number;
  readonly height: number;
}

/** The file types the upload accepts, as the file chooser wants them. */
export const IMAGE_ACCEPT = 'image/png,image/jpeg,image/webp';

/** How many bytes of a file say what it is. */
export const SIGNATURE_BYTES = 16;

const PNG = [0x89, 0x50, 0x4e, 0x47, 0x0d, 0x0a, 0x1a, 0x0a];

const matches = (bytes: Uint8Array, at: number, expected: readonly number[]) => expected.every((value, index) => bytes[at + index] === value);
const ascii = (text: string): number[] => [...text].map((character) => character.charCodeAt(0));

const u16be = (bytes: Uint8Array, at: number) => (bytes[at] << 8) | bytes[at + 1];
const u32be = (bytes: Uint8Array, at: number) => ((bytes[at] << 24) | (bytes[at + 1] << 16) | (bytes[at + 2] << 8) | bytes[at + 3]) >>> 0;
const u16le = (bytes: Uint8Array, at: number) => bytes[at] | (bytes[at + 1] << 8);
const u24le = (bytes: Uint8Array, at: number) => bytes[at] | (bytes[at + 1] << 8) | (bytes[at + 2] << 16);

/** What a file is, from its first bytes: a PNG, a JPEG or a WebP, or `null` for anything else (a GIF, an SVG, a text file called `logo.png`). */
export function sniff(bytes: Uint8Array): ImageFormat | null {
  if (matches(bytes, 0, PNG)) {
    return 'png';
  }
  if (matches(bytes, 0, [0xff, 0xd8, 0xff])) {
    return 'jpeg';
  }
  if (matches(bytes, 0, ascii('RIFF')) && matches(bytes, 8, ascii('WEBP'))) {
    return 'webp';
  }
  return null;
}

/** The size in the header of a PNG: its first chunk is always the image header. */
function pngSize(bytes: Uint8Array): ImageInfo | null {
  if (bytes.length < 24 || u32be(bytes, 8) !== 13 || !matches(bytes, 12, ascii('IHDR'))) {
    return null;
  }
  return { format: 'png', width: u32be(bytes, 16), height: u32be(bytes, 20) };
}

/** Markers that start a frame, which says the size: every start-of-frame marker but the three that are not (DHT, JPG, DAC). */
const isFrame = (marker: number) => marker >= 0xc0 && marker <= 0xcf && marker !== 0xc4 && marker !== 0xc8 && marker !== 0xcc;

/** The size in the first frame header of a JPEG, found by walking its segments (a picture with a thumbnail has its frame after a long one). */
function jpegSize(bytes: Uint8Array): ImageInfo | null {
  let at = 2;
  while (at + 3 < bytes.length) {
    if (bytes[at] !== 0xff) {
      return null;
    }

    const marker = bytes[at + 1];
    if (marker === 0xff) {
      at += 1; // fill
    } else if (marker === 0x01 || (marker >= 0xd0 && marker <= 0xd9)) {
      at += 2; // a marker with no length: restart, start and end of the image
    } else if (isFrame(marker)) {
      return at + 8 < bytes.length ? { format: 'jpeg', height: u16be(bytes, at + 5), width: u16be(bytes, at + 7) } : null;
    } else if (marker === 0xda) {
      return null; // the picture itself began and there was no frame header before it
    } else {
      at += 2 + u16be(bytes, at + 2);
    }
  }
  return null;
}

/** The size in the first chunk of a WebP, which is one of three kinds: lossy, lossless, or the extended format that has the canvas. */
function webpSize(bytes: Uint8Array): ImageInfo | null {
  if (bytes.length >= 30 && matches(bytes, 12, ascii('VP8X'))) {
    return { format: 'webp', width: u24le(bytes, 24) + 1, height: u24le(bytes, 27) + 1 };
  }
  if (bytes.length >= 25 && matches(bytes, 12, ascii('VP8L')) && bytes[20] === 0x2f) {
    const width = 1 + (bytes[21] | ((bytes[22] & 0x3f) << 8));
    const height = 1 + ((bytes[22] >> 6) | (bytes[23] << 2) | ((bytes[24] & 0x0f) << 10));
    return { format: 'webp', width, height };
  }
  if (bytes.length >= 30 && matches(bytes, 12, ascii('VP8 ')) && matches(bytes, 23, [0x9d, 0x01, 0x2a])) {
    return { format: 'webp', width: u16le(bytes, 26) & 0x3fff, height: u16le(bytes, 28) & 0x3fff };
  }
  return null;
}

/** The kind and the size of a picture, from its header, or `null` when it is not a PNG, a JPEG or a WebP, or its header is cut short or makes no sense. */
export function readImageInfo(bytes: Uint8Array): ImageInfo | null {
  switch (sniff(bytes)) {
    case 'png':
      return pngSize(bytes);
    case 'jpeg':
      return jpegSize(bytes);
    case 'webp':
      return webpSize(bytes);
    default:
      return null;
  }
}

/** How many bytes, as a person reads it: `512 B`, `38 KB`, `1.5 MB` (a KB is 1024 bytes). */
export function formatBytes(bytes: number): string {
  if (bytes < 1024) {
    return `${bytes} B`;
  }
  const kilobytes = bytes / 1024;
  if (kilobytes < 1024) {
    return `${kilobytes < 10 ? kilobytes.toFixed(1) : Math.round(kilobytes)} KB`;
  }
  return `${(kilobytes / 1024).toFixed(1)} MB`;
}

export interface ImageLimits {
  /** The most a file may weigh, in bytes. */
  readonly maxBytes: number;
  /** The most pixels a side may have; `null` is no limit. */
  readonly maxWidth: number | null;
  readonly maxHeight: number | null;
}

export type ImageProblem = 'empty' | 'type' | 'heavy' | 'unreadable' | 'large';

export type ImageCheck =
  | { readonly ok: true; readonly info: ImageInfo }
  | { readonly ok: false; readonly problem: ImageProblem; readonly info?: ImageInfo };

/** Reads the bytes of a file, or the first `count` of them. Where a file cannot be read (it was taken away) the answer is nothing. */
export async function readBytes(file: Blob, count?: number): Promise<Uint8Array | null> {
  const part = count === undefined ? file : file.slice(0, count);
  try {
    return new Uint8Array(await part.arrayBuffer());
  } catch {
    return null;
  }
}

/**
 * Whether a file may be used, in the order a person would want to hear it: it has something in it; it is a picture of a kind that is accepted (by its
 * first bytes: a text file called `logo.png` is not); it is not too heavy (which needs no more reading); its header can be read; and it has no more
 * pixels than allowed. The file is read once, and only as far as it must be.
 */
export async function checkImage(file: File, limits: ImageLimits): Promise<ImageCheck> {
  if (file.size === 0) {
    return { ok: false, problem: 'empty' };
  }

  const start = await readBytes(file, SIGNATURE_BYTES);
  if (start === null) {
    return { ok: false, problem: 'unreadable' };
  }
  if (sniff(start) === null) {
    return { ok: false, problem: 'type' };
  }
  if (file.size > limits.maxBytes) {
    return { ok: false, problem: 'heavy' };
  }

  const bytes = await readBytes(file);
  const info = bytes === null ? null : readImageInfo(bytes);
  if (info === null || info.width < 1 || info.height < 1) {
    return { ok: false, problem: 'unreadable' };
  }
  if ((limits.maxWidth !== null && info.width > limits.maxWidth) || (limits.maxHeight !== null && info.height > limits.maxHeight)) {
    return { ok: false, problem: 'large', info };
  }
  return { ok: true, info };
}
