import { ApiError } from '@erp/core';
import { of, throwError } from 'rxjs';
import { vi } from 'vitest';
import { FINANCIAL_FIELDS, saveFinancial } from './financial-save';

describe('saveFinancial', () => {
  const onStale = vi.fn();
  beforeEach(() => onStale.mockClear());

  it('hands the saved record to the form', async () => {
    expect(await saveFinancial(of({ id: 5 }), { onStale })).toEqual({ ok: true, value: { id: 5 } });
    expect(onStale).not.toHaveBeenCalled();
  });

  it('puts the server\'s words beside the fields it names, for a year that overlaps another', async () => {
    const error = new ApiError(422, 'financial.year_overlap', 'These dates overlap 2025.', { startDate: ['These dates overlap 2025.'], endDate: ['These dates overlap 2025.'] });

    expect(await saveFinancial(throwError(() => error), { onStale })).toEqual({ ok: false, fieldErrors: { startDate: ['These dates overlap 2025.'], endDate: ['These dates overlap 2025.'] } });
  });

  it.each(Object.entries(FINANCIAL_FIELDS))('puts %s beside %s when the server gave the words with no field', async (code, field) => {
    const error = new ApiError(422, code, 'Not like that.');

    expect(await saveFinancial(throwError(() => error), { onStale })).toEqual({ ok: false, fieldErrors: { [field]: ['Not like that.'] } });
  });

  it('puts a code a screen knows about beside the field it says', async () => {
    const error = new ApiError(422, 'financial.sequence_taken', 'Another period has that number.');

    expect(await saveFinancial(throwError(() => error), { onStale, fieldFor: { 'financial.sequence_taken': 'sequenceNumber' } })).toEqual({
      ok: false,
      fieldErrors: { sequenceNumber: ['Another period has that number.'] },
    });
  });

  it.each(['financial.edit_not_allowed', 'financial.year_locked', 'financial.not_draft', 'financial.is_open', 'financial.year_not_open'])(
    'keeps %s for the alert above the form: it belongs to no field',
    async (code) => {
      const error = new ApiError(422, code, 'It cannot be changed now.');

      expect(await saveFinancial(throwError(() => error), { onStale })).toEqual({ ok: false, message: 'It cannot be changed now.' });
    },
  );

  it('does not save over a record that someone else changed: the screen is told, and the form says so meanwhile', async () => {
    const failure = new ApiError(409, 'conflict.stale_record', 'The record was changed by someone else. Reload it and try again.');

    const result = await saveFinancial(throwError(() => failure), { onStale });

    expect(onStale).toHaveBeenCalledExactlyOnceWith(failure);
    expect(result).toEqual({ ok: false, message: 'Someone else changed this record while you were editing it. The latest version is being opened.' });
  });

  it('copes with a failure that is not the API\'s', async () => {
    const result = await saveFinancial(throwError(() => new Error('boom')), { onStale });

    expect(result.ok).toBe(false);
    expect(onStale).not.toHaveBeenCalled();
  });
});
