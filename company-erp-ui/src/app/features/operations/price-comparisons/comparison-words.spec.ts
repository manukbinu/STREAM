import { ApiError } from '@erp/core';
import { comparisonRefusal, isOutOfDate } from './comparison-words';

describe('what a refusal says', () => {
  it('is the server\'s own words, which are made to be acted on', () => {
    expect(comparisonRefusal(new ApiError(409, 'price_comparison.prices_changed', 'A price has changed. Look at the prices again.'))).toBe('A price has changed. Look at the prices again.');
  });

  it('is what is wrong with what was sent, each thing once', () => {
    const failure = new ApiError(400, 'validation_failed', 'One or more fields are not valid.', { currency: ['There is no currency XYZ.'], 'rates[0].rate': ['Enter a rate above zero.', 'There is no currency XYZ.'] });

    expect(comparisonRefusal(failure)).toBe('There is no currency XYZ. Enter a rate above zero.');
  });

  it('is what a stale row means to whoever decided something, and to whoever only looked', () => {
    const stale = new ApiError(409, 'conflict.stale_record', 'The record was changed.');

    expect(comparisonRefusal(stale, true)).toContain('your changes were not saved');
    expect(comparisonRefusal(stale)).toContain('It is shown as it is now.');
  });

  it('means that the comparison is another by now for some codes only', () => {
    expect(isOutOfDate(new ApiError(409, 'price_comparison.completed', ''))).toBe(true);
    expect(isOutOfDate(new ApiError(409, 'price_comparison.prices_changed', ''))).toBe(false);
    expect(isOutOfDate(new ApiError(500, 'internal_error', ''))).toBe(false);
  });
});
