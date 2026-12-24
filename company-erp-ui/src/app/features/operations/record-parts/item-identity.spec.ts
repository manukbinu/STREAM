import { itemIdentity } from './item-identity';

const NOTHING = { itemCode: null, customerLineReference: null, customerMaterialNumber: null, manufacturerName: null, partNumber: null };

describe('itemIdentity', () => {
  it('is what an item is known by besides its description, in one line', () => {
    expect(itemIdentity({ itemCode: 'SED-I001', customerLineReference: '10', customerMaterialNumber: '4711', manufacturerName: 'Flexa', partNumber: 'FG-4' })).toBe('SED-I001 · Customer line 10 · Material 4711 · Flexa FG-4');
  });

  it('leaves out what is not known, and is nothing when nothing is', () => {
    expect(itemIdentity({ ...NOTHING, manufacturerName: 'Flexa' })).toBe('Flexa');
    expect(itemIdentity({ ...NOTHING, customerLineReference: '10', partNumber: 'FG-4' })).toBe('Customer line 10 · FG-4');
    expect(itemIdentity(NOTHING)).toBe('');
  });
});
