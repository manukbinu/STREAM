import { ApiError } from '@erp/core';
import { isOutOfDate, quotationRefusal } from './quotation-words';

describe('quotationRefusal', () => {
  it('says what the server said, which is made to be acted on', () => {
    expect(quotationRefusal(new ApiError(409, 'supplier_quotation.not_sent_yet', 'Revision 1 has not been sent yet.'))).toBe('Revision 1 has not been sent yet.');
  });

  it('says that somebody else changed it, and what became of what the person typed', () => {
    const stale = new ApiError(409, 'conflict.stale_record', 'x');

    expect(quotationRefusal(stale)).toBe('Somebody else changed this quotation after you opened it. It is shown as it is now.');
    expect(quotationRefusal(stale, true)).toContain('so yours were not saved');
  });

  it('says what is wrong with the fields when there is no field to say it beside, each once', () => {
    const refused = new ApiError(400, 'validation', 'One or more fields are not right.', { number: ['It is gone.'], other: ['It is gone.', 'Choose another.'] });

    expect(quotationRefusal(refused)).toBe('It is gone. Choose another.');
  });
});

describe('isOutOfDate', () => {
  it.each(['conflict.stale_record', 'supplier_quotation.newer_version', 'supplier_quotation.not_the_latest', 'supplier_quotation.version_stays'])('is true for %s: the quotation is read again', (code) => {
    expect(isOutOfDate(new ApiError(409, code, 'x'))).toBe(true);
  });

  it.each(['supplier_quotation.no_recipient', 'mail.delivery_failed', 'internal_error'])('is false for %s: nothing of the quotation has moved', (code) => {
    expect(isOutOfDate(new ApiError(422, code, 'x'))).toBe(false);
  });
});
