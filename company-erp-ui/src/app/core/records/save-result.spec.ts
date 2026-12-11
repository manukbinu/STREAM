import { ApiError } from '../http/api-error';
import { of, throwError } from 'rxjs';
import { saveRecord, textOrNull } from './save-result';

describe('saveRecord', () => {
  it('hands the saved record to the form', async () => {
    expect(await saveRecord(of({ id: 5 }))).toEqual({ ok: true, value: { id: 5 } });
  });

  it('puts the server\'s words beside the fields they are about', async () => {
    const error = new ApiError(400, 'validation_failed', 'One or more validation errors occurred.', { code: ['Enter a code.'] });

    expect(await saveRecord(throwError(() => error))).toEqual({ ok: false, fieldErrors: { code: ['Enter a code.'] } });
  });

  it('puts a refusal that has only a code beside the field the code belongs to', async () => {
    const error = new ApiError(409, 'company.code_taken', 'Another company already has this code.');

    expect(await saveRecord(throwError(() => error), { 'company.code_taken': 'code' })).toEqual({
      ok: false,
      fieldErrors: { code: ['Another company already has this code.'] },
    });
  });

  it('keeps what belongs to no field for the alert above the form', async () => {
    const error = new ApiError(409, 'conflict.stale_record', 'The record was changed by someone else. Reload it and try again.');

    expect(await saveRecord(throwError(() => error))).toEqual({ ok: false, message: 'The record was changed by someone else. Reload it and try again.' });
  });

  it('copes with a failure that is not the API\'s', async () => {
    const result = await saveRecord(throwError(() => new Error('boom')));

    expect(result.ok).toBe(false);
  });
});

describe('textOrNull', () => {
  it.each([
    [null, null],
    [undefined, null],
    ['', null],
    ['   ', null],
    [' Northwind ', 'Northwind'],
  ])('turns %j into %j', (value, expected) => {
    expect(textOrNull(value)).toBe(expected);
  });
});
