import { MANUFACTURER_CATEGORY_CODE, isManufacturerCategory } from './manufacturer-category';

describe('the Manufacturer supplier category', () => {
  it('is the one whose code is MANUFACTURER, however it is spaced or capitalised', () => {
    expect(MANUFACTURER_CATEGORY_CODE).toBe('MANUFACTURER');
    expect(isManufacturerCategory({ code: 'MANUFACTURER' })).toBe(true);
    expect(isManufacturerCategory({ code: ' manufacturer ' })).toBe(true);
  });

  it('is not any other category, nor one whose code only holds the word', () => {
    expect(isManufacturerCategory({ code: 'STOCKIST' })).toBe(false);
    expect(isManufacturerCategory({ code: 'MANUFACTURER-2' })).toBe(false);
    expect(isManufacturerCategory({ code: '' })).toBe(false);
  });

  it('is what the record says when it says, whatever its code', () => {
    expect(isManufacturerCategory({ code: 'STOCKIST', isManufacturer: true })).toBe(true);
    expect(isManufacturerCategory({ code: 'MANUFACTURER', isManufacturer: false })).toBe(false);
  });
});
