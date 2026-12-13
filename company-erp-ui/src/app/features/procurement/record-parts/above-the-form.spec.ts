import type { FormSaveResult } from '@erp/ui';
import { sayAboveTheForm } from './above-the-form';

describe('sayAboveTheForm', () => {
  it('leaves a save that worked as it is', () => {
    const worked: FormSaveResult<number> = { ok: true, value: 3 };

    expect(sayAboveTheForm(worked, ['customerCodes'])).toBe(worked);
  });

  it('leaves a refusal that is about a field as it is', () => {
    const refused: FormSaveResult = { ok: false, fieldErrors: { code: ['Another item already has this ID.'] } };

    expect(sayAboveTheForm(refused, ['customerCodes'])).toBe(refused);
  });

  it('moves what is said about a table into the message for the whole form, and keeps the rest beside its fields', () => {
    const refused: FormSaveResult = {
      ok: false,
      fieldErrors: { customerCodes: ['A customer’s number is listed twice.'], supplierIds: ['One of the suppliers cannot be chosen.'] },
    };

    expect(sayAboveTheForm(refused, ['customerCodes'])).toEqual({
      ok: false,
      message: 'A customer’s number is listed twice.',
      fieldErrors: { supplierIds: ['One of the suppliers cannot be chosen.'] },
    });
  });
});
