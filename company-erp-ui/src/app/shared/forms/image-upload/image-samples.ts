// Pictures made by hand, for the tests of the image upload and of the screens that use it: the smallest files that have the header of each kind, with the
// size they are said to have. They are not meant to be drawn: a header is all the client reads.

const u32be = (value: number) => [(value >>> 24) & 0xff, (value >>> 16) & 0xff, (value >>> 8) & 0xff, value & 0xff];
const u16be = (value: number) => [(value >>> 8) & 0xff, value & 0xff];
const u16le = (value: number) => [value & 0xff, (value >>> 8) & 0xff];
const u24le = (value: number) => [value & 0xff, (value >>> 8) & 0xff, (value >>> 16) & 0xff];
const ascii = (text: string) => [...text].map((character) => character.charCodeAt(0));

/** A PNG header of this size (and a little more, so that it is not nothing). */
export function pngBytes(width: number, height: number): Uint8Array {
  return Uint8Array.from([0x89, ...ascii('PNG'), 0x0d, 0x0a, 0x1a, 0x0a, ...u32be(13), ...ascii('IHDR'), ...u32be(width), ...u32be(height), 8, 6, 0, 0, 0, 0, 0, 0, 0, ...u32be(0), ...ascii('IEND')]);
}

/** A JPEG whose frame header comes after a segment of the length that real ones have (a camera's metadata), to show that it is looked for. */
export function jpegBytes(width: number, height: number, metadata = 40): Uint8Array {
  const app = [0xff, 0xe1, ...u16be(metadata + 2), ...new Array<number>(metadata).fill(0x45)];
  const frame = [0xff, 0xc0, ...u16be(17), 8, ...u16be(height), ...u16be(width), 3, 1, 0x22, 0, 2, 0x11, 1, 3, 0x11, 1];
  return Uint8Array.from([0xff, 0xd8, ...app, ...frame, 0xff, 0xda, 0x00, 0x02, 0xff, 0xd9]);
}

/** A WebP of one of its three kinds. */
export function webpBytes(width: number, height: number, kind: 'extended' | 'lossless' | 'lossy' = 'extended'): Uint8Array {
  const riff = (chunk: number[]) => Uint8Array.from([...ascii('RIFF'), ...u32be(chunk.length + 4).reverse(), ...ascii('WEBP'), ...chunk]);
  if (kind === 'extended') {
    const payload = [0x10, 0, 0, 0, ...u24le(width - 1), ...u24le(height - 1)];
    return riff([...ascii('VP8X'), ...u32be(payload.length).reverse(), ...payload]);
  }
  if (kind === 'lossless') {
    const w = width - 1;
    const h = height - 1;
    const packed = [w & 0xff, ((w >> 8) & 0x3f) | ((h & 0x03) << 6), (h >> 2) & 0xff, (h >> 10) & 0x0f];
    const payload = [0x2f, ...packed, 0, 0, 0, 0];
    return riff([...ascii('VP8L'), ...u32be(payload.length).reverse(), ...payload]);
  }
  const payload = [0x30, 0x01, 0x00, 0x9d, 0x01, 0x2a, ...u16le(width), ...u16le(height), 0, 0, 0, 0];
  return riff([...ascii('VP8 '), ...u32be(payload.length).reverse(), ...payload]);
}

/** A GIF, an SVG with a script in it, and plain text: files that are not accepted, whatever they are called. */
export const GIF = Uint8Array.from([...ascii('GIF89a'), 1, 0, 1, 0, 0, 0, 0]);
export const SVG = Uint8Array.from(ascii('<svg xmlns="http://www.w3.org/2000/svg"><script>alert(1)</script></svg>'));
export const TEXT = Uint8Array.from(ascii('This is not a picture, though its name says it is.'));

/** A file of these bytes, called what it is called and declared to be of the type it is declared to be (the name and the type are never believed). */
export function fileOf(bytes: Uint8Array, name: string, type = ''): File {
  return new File([bytes as BlobPart], name, { type });
}
