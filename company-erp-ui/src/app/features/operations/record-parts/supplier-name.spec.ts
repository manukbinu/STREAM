import { joinNames, sentence, supplierLabel } from './supplier-name';

describe('supplierLabel', () => {
  it('is the ID and the name', () => {
    expect(supplierLabel({ code: 'SED-S001', name: 'Example Supplies LLC' })).toBe('SED-S001 · Example Supplies LLC');
  });

  it.each([null, undefined, ''])('is the ID alone when no name came with it (%s)', (name) => {
    expect(supplierLabel({ code: 'SED-S001', name })).toBe('SED-S001');
  });
});

describe('joinNames', () => {
  it('says names the way a person would', () => {
    expect(joinNames([])).toBe('');
    expect(joinNames(['S-1'])).toBe('S-1');
    expect(joinNames(['S-1', 'S-2'])).toBe('S-1 and S-2');
    expect(joinNames(['S-1', 'S-2', 'S-3'])).toBe('S-1; S-2 and S-3');
  });
});

describe('sentence', () => {
  it('ends in one full stop, also when the name it ends in has one of its own', () => {
    expect(sentence('Sent to SED-S001 · Example Supplies LLC')).toBe('Sent to SED-S001 · Example Supplies LLC.');
    expect(sentence('Sent to SED-S002 · Sample S.p.A.')).toBe('Sent to SED-S002 · Sample S.p.A.');
  });
});
