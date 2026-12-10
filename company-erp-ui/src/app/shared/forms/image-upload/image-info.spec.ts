import { IMAGE_ACCEPT, checkImage, formatBytes, readBytes, readImageInfo, sniff } from './image-info';
import { GIF, SVG, TEXT, fileOf, jpegBytes, pngBytes, webpBytes } from './image-samples';

const LIMITS = { maxBytes: 1_048_576, maxWidth: 1024, maxHeight: 1024 };

describe('what a file is, by its first bytes', () => {
  it.each([
    ['a PNG', pngBytes(10, 10), 'png'],
    ['a JPEG', jpegBytes(10, 10), 'jpeg'],
    ['a WebP', webpBytes(10, 10), 'webp'],
  ])('knows %s', (_name, bytes, format) => {
    expect(sniff(bytes)).toBe(format);
  });

  it.each([
    ['a GIF', GIF],
    ['an SVG, script and all', SVG],
    ['text', TEXT],
    ['nothing', new Uint8Array()],
    ['a RIFF that is not a WebP', Uint8Array.from([0x52, 0x49, 0x46, 0x46, 0, 0, 0, 0, 0x41, 0x56, 0x49, 0x20])],
    ['a PNG that is cut short of its signature', pngBytes(1, 1).slice(0, 5)],
  ])('does not take %s for one', (_name, bytes) => {
    expect(sniff(bytes)).toBeNull();
  });

  it('accepts the three kinds in the file chooser, and no others', () => {
    expect(IMAGE_ACCEPT.split(',')).toEqual(['image/png', 'image/jpeg', 'image/webp']);
  });
});

describe('how many pixels, from the header', () => {
  it('reads a PNG', () => {
    expect(readImageInfo(pngBytes(640, 480))).toEqual({ format: 'png', width: 640, height: 480 });
    expect(readImageInfo(pngBytes(4096, 1))).toEqual({ format: 'png', width: 4096, height: 1 });
  });

  it('reads a JPEG, past the metadata that comes before its frame', () => {
    expect(readImageInfo(jpegBytes(800, 600))).toEqual({ format: 'jpeg', width: 800, height: 600 });
    expect(readImageInfo(jpegBytes(1920, 1080, 2000))).toEqual({ format: 'jpeg', width: 1920, height: 1080 });
  });

  it.each(['extended', 'lossless', 'lossy'] as const)('reads a WebP of the %s kind', (kind) => {
    expect(readImageInfo(webpBytes(321, 123, kind))).toEqual({ format: 'webp', width: 321, height: 123 });
    expect(readImageInfo(webpBytes(16383, 1, kind))).toEqual({ format: 'webp', width: 16383, height: 1 });
  });

  it('has nothing for what it cannot read: a header that is cut short, or makes no sense', () => {
    expect(readImageInfo(pngBytes(10, 10).slice(0, 20))).toBeNull();
    expect(readImageInfo(jpegBytes(10, 10).slice(0, 12))).toBeNull();
    expect(readImageInfo(webpBytes(10, 10).slice(0, 20))).toBeNull();
    expect(readImageInfo(Uint8Array.from([0xff, 0xd8, 0xff, 0x00, 0x11, 0x22]))).toBeNull();
    expect(readImageInfo(Uint8Array.from([0xff, 0xd8, 0xff, 0xda, 0x00, 0x02, 0xff, 0xd9]))).toBeNull();
    expect(readImageInfo(GIF)).toBeNull();
    expect(readImageInfo(new Uint8Array())).toBeNull();
  });

  it('does not take the first chunk of a PNG for its header unless it is one', () => {
    const wrong = pngBytes(10, 10);
    wrong.set([0x58, 0x58, 0x58, 0x58], 12);

    expect(readImageInfo(wrong)).toBeNull();
  });
});

describe('formatBytes', () => {
  it.each([
    [0, '0 B'],
    [512, '512 B'],
    [1024, '1.0 KB'],
    [1536, '1.5 KB'],
    [38 * 1024, '38 KB'],
    [1024 * 1024, '1.0 MB'],
    [4 * 1024 * 1024, '4.0 MB'],
    [1.5 * 1024 * 1024, '1.5 MB'],
  ])('%s bytes is %s', (bytes, text) => {
    expect(formatBytes(bytes)).toBe(text);
  });
});

describe('checkImage', () => {
  it('takes a picture within the limits, and says what it measures', async () => {
    expect(await checkImage(fileOf(pngBytes(512, 256), 'logo.png', 'image/png'), LIMITS)).toEqual({ ok: true, info: { format: 'png', width: 512, height: 256 } });
    expect(await checkImage(fileOf(jpegBytes(1024, 1024), 'photo.jpg'), LIMITS)).toMatchObject({ ok: true });
    expect(await checkImage(fileOf(webpBytes(100, 100, 'lossless'), 'banner.webp'), LIMITS)).toMatchObject({ ok: true });
  });

  it('takes any number of pixels when there is no limit on them', async () => {
    expect(await checkImage(fileOf(pngBytes(9000, 9000), 'big.png'), { maxBytes: 1_048_576, maxWidth: null, maxHeight: null })).toMatchObject({ ok: true });
  });

  it('refuses a file with nothing in it', async () => {
    expect(await checkImage(fileOf(new Uint8Array(), 'empty.png', 'image/png'), LIMITS)).toEqual({ ok: false, problem: 'empty' });
  });

  it.each([
    ['a GIF', GIF, 'logo.gif', 'image/gif'],
    ['an SVG with a script', SVG, 'logo.svg', 'image/svg+xml'],
    ['text called a PNG', TEXT, 'logo.png', 'image/png'],
    ['a GIF called a JPEG, whatever the browser says it is', GIF, 'logo.jpg', 'image/jpeg'],
  ])('refuses %s, by what it is and not by what it is called', async (_name, bytes, name, type) => {
    expect(await checkImage(fileOf(bytes, name, type), LIMITS)).toEqual({ ok: false, problem: 'type' });
  });

  it('accepts a PNG whatever its name or declared type says: the bytes are what count', async () => {
    expect(await checkImage(fileOf(pngBytes(10, 10), 'notes.txt', 'text/plain'), LIMITS)).toMatchObject({ ok: true });
  });

  it('refuses a file that weighs too much, without reading it all', async () => {
    const heavy = fileOf(pngBytes(10, 10), 'a.png');

    expect(await checkImage(heavy, { ...LIMITS, maxBytes: 10 })).toEqual({ ok: false, problem: 'heavy' });
  });

  it('says it is not a picture before it says it is too heavy, for a big file that is not one', async () => {
    const big = fileOf(new Uint8Array(2_000_000).fill(65), 'huge.png', 'image/png');

    expect(await checkImage(big, LIMITS)).toEqual({ ok: false, problem: 'type' });
  });

  it('refuses a picture with too many pixels on a side, and says what it measures', async () => {
    expect(await checkImage(fileOf(pngBytes(1025, 10), 'wide.png'), LIMITS)).toEqual({ ok: false, problem: 'large', info: { format: 'png', width: 1025, height: 10 } });
    expect(await checkImage(fileOf(pngBytes(10, 4096), 'tall.png'), LIMITS)).toMatchObject({ ok: false, problem: 'large' });
  });

  it('refuses a header that is cut short, or says the picture has no pixels', async () => {
    expect(await checkImage(fileOf(pngBytes(10, 10).slice(0, 20), 'cut.png'), LIMITS)).toEqual({ ok: false, problem: 'unreadable' });
    expect(await checkImage(fileOf(pngBytes(0, 10), 'flat.png'), LIMITS)).toEqual({ ok: false, problem: 'unreadable' });
  });

  it('is never fooled by a polyglot: a file that starts as a picture and goes on as something else is judged by its header, and the server judges the rest', async () => {
    const polyglot = Uint8Array.from([...pngBytes(10, 10), ...TEXT]);

    expect(await checkImage(fileOf(polyglot, 'x.png'), LIMITS)).toMatchObject({ ok: true });
  });

  it('says a file it could not read is not usable', async () => {
    const taken = { size: 10, slice: () => ({ arrayBuffer: () => Promise.reject(new Error('gone')) }) } as unknown as File;

    expect(await checkImage(taken, LIMITS)).toEqual({ ok: false, problem: 'unreadable' });
    expect(await readBytes(new Blob(['x']), 1)).toEqual(Uint8Array.from([0x78]));
  });
});
