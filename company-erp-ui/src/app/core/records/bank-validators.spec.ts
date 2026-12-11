import { FormControl } from '@angular/forms';
import { compactBankNumber, groupedIban, iban, isIban, isSwiftCode, swiftCode } from './bank-validators';

describe('bank numbers', () => {
  it.each([
    'AE070331234567890123456',
    'ae07 0331 2345 6789 0123 456',
    'GB82WEST12345698765432',
    'DE89370400440532013000',
    'SA0380000000608010167519',
    'QA58DOHB00001234567890ABCDEFG',
    'KW81CBKU0000000000001234560101',
    'FR1420041010050500013M02606',
    'NO9386011117947',
    'ZZ96ABCDEFGHIJK1',
  ])('accepts the IBAN %s', (value) => expect(isIban(value)).toBe(true));

  it.each(['AE070331234567890123457', 'DE89370400440532013001', 'AE0703312345678901234', '070331234567890123456AE', 'AE07', 'AE07-0331-2345-6789-0123-456'])(
    'refuses the IBAN %s',
    (value) => expect(isIban(value)).toBe(false),
  );

  it.each([
    ['EBILAEAD', true],
    ['ebil ae ad', true],
    ['DEUTDEFF500', true],
    ['EBILAEA', false],
    ['EBILAEADXX', false],
    ['EB1LAEAD', false],
  ])('judges the SWIFT code %s', (value, ok) => expect(isSwiftCode(value)).toBe(ok));

  it('lets an empty box be, and says which rule a wrong one broke', () => {
    expect(iban(new FormControl(''))).toBeNull();
    expect(iban(new FormControl('AE12'))).toEqual({ iban: true });
    expect(swiftCode(new FormControl('  '))).toBeNull();
    expect(swiftCode(new FormControl('X'))).toEqual({ swiftCode: true });
  });

  it('stores a number without spaces and shows an IBAN in fours', () => {
    expect(compactBankNumber(' ae07 0331 2345 6789 0123 456 ')).toBe('AE070331234567890123456');
    expect(groupedIban('AE070331234567890123456')).toBe('AE07 0331 2345 6789 0123 456');
    expect(groupedIban('NO9386011117')).toBe('NO93 8601 1117');
  });
});
