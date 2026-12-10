import { ApiError } from '@erp/core';
import type { LoginPageSettings } from '../settings-models';
import { adjustedAccent, inputOf, inputOfSettings, sameLoginPage, uploadErrorText, weightNote } from './login-page-form';

const TEXT = { headline: 'Welcome', message: 'Hello', accentColor: '#0d9488', backgroundColor: '#0f2a22' };

describe('what is sent for the sign-in page', () => {
  it('is what the form holds, and the ids of the pictures the page has', () => {
    expect(inputOf(TEXT, 7, 8)).toEqual({ headline: 'Welcome', message: 'Hello', accentColor: '#0d9488', backgroundColor: '#0f2a22', logoAssetId: 7, backgroundAssetId: 8 });
  });

  it('is nothing for what is blank, and tidies the ends of the words', () => {
    expect(inputOf({ headline: '   ', message: '\n \n', accentColor: null, backgroundColor: null }, null, null)).toEqual({
      headline: null,
      message: null,
      accentColor: null,
      backgroundColor: null,
      logoAssetId: null,
      backgroundAssetId: null,
    });
    expect(inputOf({ ...TEXT, headline: '  Welcome  ', message: '  Line one\n\nLine two  ' }, null, null)).toMatchObject({ headline: 'Welcome', message: 'Line one\n\nLine two' });
  });

  it('keeps the lines of the message, as the server has them', () => {
    expect(inputOf({ ...TEXT, message: 'One\r\nTwo\rThree' }, null, null).message).toBe('One\nTwo\nThree');
  });

  it('is what the server holds, when it is as it was', () => {
    const settings: LoginPageSettings = { headline: 'Welcome', message: 'Hello', accentColor: '#0d9488', backgroundColor: '#0f2a22', logoAssetId: 7, backgroundAssetId: 8, logo: null, background: null };

    expect(sameLoginPage(inputOf(TEXT, 7, 8), inputOfSettings(settings))).toBe(true);
  });

  it('is another page when a word, a colour or a picture is not the same', () => {
    const base = inputOf(TEXT, 7, 8);

    for (const change of [{ headline: 'Hi' }, { message: null }, { accentColor: null }, { backgroundColor: '#000000' }, { logoAssetId: null }, { backgroundAssetId: 9 }]) {
      expect(sameLoginPage(base, { ...base, ...change })).toBe(false);
    }
  });
});

describe('why a picture was not taken', () => {
  it('is the server\'s own words, which it says against the file', () => {
    const error = new ApiError(400, 'media.unsupported_type', 'One or more validation errors occurred.', { file: ['Choose a PNG, JPEG or WebP picture.'] });

    expect(uploadErrorText(error, 'login-logo')).toBe('Choose a PNG, JPEG or WebP picture.');
  });

  it('says how large a file may be when the gateway stopped it, which says nothing more', () => {
    const error = new ApiError(413, 'error', 'That did not work. Try again.');

    expect(uploadErrorText(error, 'login-logo')).toBe('The file is too large to upload. A logo may be 5 MB.');
    expect(uploadErrorText(error, 'login-background')).toBe('The file is too large to upload. A background may be 5 MB.');
  });

  it('is what the answer said, otherwise', () => {
    expect(uploadErrorText(new ApiError(422, 'media.storage_unavailable', 'Pictures cannot be kept just now.'), 'login-logo')).toBe('Pictures cannot be kept just now.');
    expect(uploadErrorText(new ApiError(0, 'network_error', 'The server cannot be reached.'), 'login-logo')).toBe('The server cannot be reached.');
  });
});

describe('the colour the page really has', () => {
  it('is nothing when there is no accent', () => {
    expect(adjustedAccent(null, 'light')).toBeNull();
  });

  it('is nothing when the colour reads as it is', () => {
    expect(adjustedAccent('#2563eb', 'light')).toBeNull();
  });

  it('is the colour that was moved, where the one chosen would not read on the card', () => {
    const light = adjustedAccent('#fde047', 'light');

    expect(light).toMatch(/^#[0-9a-f]{6}$/);
    expect(light).not.toBe('#fde047');
  });
});

describe('what a picture weighs, said beside it', () => {
  it('is its weight, with a word about it when it is heavy, and nothing when there is no picture', () => {
    expect(weightNote(undefined)).toBe('');
    expect(weightNote(5120)).toBe('This picture weighs 5.0 KB.');
    expect(weightNote(3_355_443)).toBe('This picture weighs 3.2 MB. Everybody who signs in loads it: a lighter one makes the page quicker.');
  });
});
