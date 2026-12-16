import { DELETED_TYPES, deletedTypesFor, logOf, type DeletedRow, type DeletedType } from './deleted-types';

const typeOf = (key: string) => DELETED_TYPES.find((type) => type.key === key) as DeletedType;
const country = (code: string | null) => (code === 'DE' ? 'Germany' : (code ?? ''));
const fieldsOf = (key: string, row: object) => Object.fromEntries(typeOf(key).fieldsOf({ id: 1, isDeleted: true, ...row } as DeletedRow, { countryName: country }));

describe('the records of Procurement that can be brought back', () => {
  it.each([
    ['items', 'Items', 'item', 'Item', 'procurement.basic.items.item'],
    ['manufacturers', 'Manufacturers', 'manufacturer', 'Manufacturer', 'procurement.basic.manufacturers.manufacturer'],
    ['product-groups', 'Item groups', 'item group', 'ProductGroup', 'procurement.basic.product-groups.product-group'],
    ['units-of-measure', 'Units of measure', 'unit of measure', 'UnitOfMeasure', 'procurement.basic.units-of-measure.unit-of-measure'],
  ])('%s are asked of the Procurement module, by the name the activity log knows them by, under their own permissions', (key, plural, noun, entity, page) => {
    const type = typeOf(key);

    expect(type).toMatchObject({ module: 'procurement', plural, noun, entity });
    expect(type.permissions).toEqual({ view: `${page}.view`, restore: `${page}.restore` });
    // They belong to a company and to no branch or period: restoring one changes nothing about where the person works.
    expect(type).toMatchObject({ needsCompany: true, changesContext: false });
    expect(type.path).toBeUndefined();
    expect(logOf(type, { id: 1, isDeleted: true }).entity).toBe(entity);
  });

  it('come after those of Operations and before the themes', () => {
    const keys = DELETED_TYPES.map((type) => type.key);

    // The RFQs are the last of Operations' own.
    expect(keys.slice(keys.indexOf('rfqs'), keys.indexOf('themes') + 1)).toEqual(['rfqs', 'items', 'manufacturers', 'product-groups', 'units-of-measure', 'themes']);
  });

  it('are offered to a person for each kind they may view, and only those', () => {
    const only = (page: string) => deletedTypesFor((code) => code === `${page}.view`).map((type) => type.key);

    // The themes of the person are theirs to see without a permission, so they are always there.
    expect(only('procurement.basic.items.item')).toEqual(['items', 'themes']);
    expect(only('procurement.basic.units-of-measure.unit-of-measure')).toEqual(['units-of-measure', 'themes']);
    expect(only('procurement.basic.product-groups.product-group')).toEqual(['product-groups', 'themes']);
    expect(deletedTypesFor(() => false).map((type) => type.key)).toEqual(['themes']);
  });

  it('say an item by its ID and name, with its customers\' part numbers and its suppliers by their IDs, and never a supplier by its name', () => {
    const row = {
      code: 'SED-I001',
      name: 'Hex bolt M8',
      specification: 'Stainless steel.',
      mainGroup: { number: '12', description: 'Fasteners' },
      subGroup: { number: '1210', description: 'Bolts' },
      unit: 'PCS',
      // As the record of an item says them: each with its id, its label and the numbers it gives the item.
      manufacturers: [
        { id: 6, name: '29010420 · Acme Fasteners', partNumber: 'AF-100', modelNumber: 'M-7', serialNumber: null, drawingNumber: null, positionNumber: null, tagNumber: null, assemblyNumber: null },
        { id: 7, name: 'Bolt & Co', partNumber: null, modelNumber: null, serialNumber: null, drawingNumber: null, positionNumber: null, tagNumber: null, assemblyNumber: null },
      ],
      customerCodes: [
        { customerCode: 'SED-C001', materialNumber: 'AE-100' },
        { customerCode: 'SED-C002', materialNumber: 'NW-7' },
      ],
      suppliers: [{ code: 'SED-S003' }, { code: 'SED-S008' }],
      isActive: false,
      createdAt: '2026-12-01T09:00:00Z',
      modifiedAt: null,
    };
    const type = typeOf('items');

    expect(type.codeOf(row as unknown as DeletedRow)).toBe('SED-I001');
    expect(type.nameOf(row as unknown as DeletedRow)).toBe('Hex bolt M8');
    expect(fieldsOf('items', row)).toMatchObject({
      'Item ID': 'SED-I001',
      Name: 'Hex bolt M8',
      Specification: 'Stainless steel.',
      'Main group': '12 — Fasteners',
      'Sub group': '1210 — Bolts',
      'Unit of measure': 'PCS',
      Manufacturers: '29010420 · Acme Fasteners; Bolt & Co',
      // Each manufacturer with the numbers it gives the item: one that gives none is not named again.
      'Manufacturer part numbers': '29010420 · Acme Fasteners: Part number AF-100, Model number M-7',
      'Customer part numbers': 'SED-C001: AE-100, SED-C002: NW-7',
      Suppliers: 'SED-S003, SED-S008',
      'Was active': 'No',
    });
  });

  it('say an item that is only a row of the list without what the list does not carry', () => {
    const fields = fieldsOf('items', { code: 'SED-I001', name: 'Hex bolt M8', mainGroup: null, subGroup: null, unit: null, manufacturers: [], partNumbers: [], isActive: true, createdAt: '2026-12-01T09:00:00Z', modifiedAt: null });

    expect(fields['Customer part numbers']).toBeFalsy();
    expect(fields['Suppliers']).toBeFalsy();
    expect(fields['Manufacturers']).toBeFalsy();
    expect(fields['Manufacturer part numbers']).toBeFalsy();
    expect(fields['Main group']).toBeNull();
    expect(fields['Sub group']).toBeNull();
  });

  it('say the manufacturers of an item that a row of the list names by their labels, one after the other, so that a name with a comma in it stays one', () => {
    const fields = fieldsOf('items', { code: 'SED-I001', name: 'Hex bolt M8', mainGroup: null, subGroup: null, unit: null, manufacturers: ['29010420 · Acme Fasteners', '29010421 · ACME, INC.', 'Bolt & Co'], partNumbers: [], isActive: true, createdAt: '2026-12-01T09:00:00Z', modifiedAt: null });

    expect(fields['Manufacturers']).toBe('29010420 · Acme Fasteners; 29010421 · ACME, INC.; Bolt & Co');
  });

  it('say the part numbers of an item that a row of the list names, each once, and not which manufacturer gives which: the list does not carry that', () => {
    const fields = fieldsOf('items', { code: 'SED-I001', name: 'Hex bolt M8', mainGroup: null, subGroup: null, unit: null, manufacturers: ['29010420 · Acme Fasteners', 'Bolt & Co'], partNumbers: ['AF-100', 'BC-9'], isActive: true, createdAt: '2026-12-01T09:00:00Z', modifiedAt: null });

    expect(fields['Manufacturer part numbers']).toBe('AF-100; BC-9');
  });

  it('say each of the seven numbers a manufacturer gives an item, in words, by the manufacturer that gives it, and none that it does not give', () => {
    const maker = { id: 6, name: '29010420 · Acme, Inc.', partNumber: 'P-1', modelNumber: 'M-2', serialNumber: 'S-3', drawingNumber: 'D-4', positionNumber: 'N-5', tagNumber: 'T-6', assemblyNumber: 'A-7' };
    const fields = fieldsOf('items', { code: 'SED-I001', name: 'Hex bolt M8', mainGroup: null, subGroup: null, unit: null, manufacturers: [maker, { ...maker, id: 7, name: 'Bolt & Co', partNumber: null, modelNumber: '', serialNumber: null, drawingNumber: null, positionNumber: null, tagNumber: 'T-9', assemblyNumber: null }], isActive: true, createdAt: '2026-12-01T09:00:00Z', modifiedAt: null });

    expect(fields['Manufacturer part numbers']).toBe(
      '29010420 · Acme, Inc.: Part number P-1, Model number M-2, Serial number S-3, Drawing number D-4, Position number N-5, Tag number T-6, Assembly number A-7; Bolt & Co: Tag number T-9',
    );
  });

  it('say a unit of measure by its code and name, and the other names it goes by', () => {
    const type = typeOf('units-of-measure');
    const row = { code: 'KG', name: 'Kilogram', aliases: ['Kilo', 'Kgs'], isActive: true };

    expect(type.codeOf(row as unknown as DeletedRow)).toBe('KG');
    expect(type.columns).toBeUndefined();
    expect(fieldsOf('units-of-measure', row)).toEqual({ Code: 'KG', Name: 'Kilogram', 'Other names': 'Kilo, Kgs', 'Was active': 'Yes' });
    expect(fieldsOf('units-of-measure', { ...row, aliases: [] })['Other names']).toBeNull();
  });

  it('say a manufacturer by its ID and then its name, and in the list whether it was in use', () => {
    const manufacturer = { code: '29010420', name: 'Acme Fasteners', countryCode: 'DE', aliases: ['Acme'], isActive: false };

    const type = typeOf('manufacturers');
    expect(type.codeOf(manufacturer as unknown as DeletedRow)).toBe('29010420 · Acme Fasteners');
    expect(type.nameOf(manufacturer as unknown as DeletedRow)).toBe('29010420 · Acme Fasteners');
    expect(type.columns?.first).toBe('ID and name');
    expect(type.columns?.second).toBe('Was active');
    expect(type.columns?.secondOf(manufacturer as unknown as DeletedRow)).toBe(manufacturer.isActive ? 'Yes' : 'No');
    expect(fieldsOf('manufacturers', manufacturer)).toEqual({ 'Manufacturer ID': '29010420', Name: 'Acme Fasteners', Country: 'Germany', 'Other names': 'Acme', 'Was active': 'No' });
  });

  it('say a manufacturer that has no ID by its name alone', () => {
    const manufacturer = { code: null, name: 'Acme Fasteners', countryCode: 'DE', aliases: [], isActive: true };

    const type = typeOf('manufacturers');
    expect(type.codeOf(manufacturer as unknown as DeletedRow)).toBe('Acme Fasteners');
    expect(type.nameOf(manufacturer as unknown as DeletedRow)).toBe('Acme Fasteners');
    expect(fieldsOf('manufacturers', manufacturer)['Manufacturer ID']).toBeNull();
    // A record the server sent before it had IDs says none at all: the same.
    expect(type.codeOf({ name: 'Old', countryCode: null, aliases: [], isActive: true } as unknown as DeletedRow)).toBe('Old');
  });

  it('say a item group by its number and description, with the groups it sat under, and in the list by its number first', () => {
    const type = typeOf('product-groups');
    const product = {
      level: 'product',
      number: '101010',
      description: 'Hand tools',
      mainGroup: { number: '10', description: 'Tools' },
      subGroup: { number: '1010', description: 'Manual tools' },
      isActive: false,
    };
    const main = { level: 'main', number: '10', description: 'Tools', mainGroup: null, subGroup: null, isActive: true };

    expect(type.codeOf(product as unknown as DeletedRow)).toBe('101010');
    expect(type.nameOf(product as unknown as DeletedRow)).toBe('101010 — Hand tools');
    expect(type.columns?.first).toBe('Number');
    expect(type.columns?.second).toBe('Description');
    expect(type.columns?.secondOf(product as unknown as DeletedRow)).toBe('Hand tools');
    expect(fieldsOf('product-groups', product)).toEqual({
      Number: '101010',
      Description: 'Hand tools',
      Type: 'Item group',
      'Main group': '10 — Tools',
      'Sub group': '1010 — Manual tools',
      'Was active': 'No',
    });
    expect(fieldsOf('product-groups', main)).toEqual({ Number: '10', Description: 'Tools', Type: 'Main group', 'Main group': null, 'Sub group': null, 'Was active': 'Yes' });
  });
});

describe('the RFQs that can be brought back', () => {
  const rfq = {
    number: 'RFQ-26-00001',
    status: 'returned',
    customerCode: 'SED-C001',
    customerName: 'Acme Energy LLC',
    customerRfqNumber: '6000158172',
    rfqDate: '2026-12-01',
    title: 'Pumps for the plant',
    buyerName: 'Aisha',
    buyerEmail: 'aisha@acme.test',
    currency: 'USD',
    incoterm: 'DAP',
    incotermPlace: 'Abu Dhabi',
    shipTo: 'Mussafah yard',
    remarks: 'Urgent',
    createdByName: 'Aisha Khan',
    branchName: 'Stream Energy',
    createdAt: '2026-12-01T09:00:00Z',
    modifiedAt: null,
  };

  it('are asked of the Operations module, by the name the activity log knows them by, under the permissions of their own page', () => {
    const type = typeOf('rfqs');

    expect(type).toMatchObject({ module: 'operations', plural: 'RFQs', noun: 'RFQ', entity: 'Rfq' });
    // The RFQs are on the Activity menu of Operations, not on its Basic one.
    expect(type.permissions).toEqual({ view: 'operations.activity.rfqs.rfq.view', restore: 'operations.activity.rfqs.rfq.restore' });
    // They belong to a company (and to a branch of it): there is nothing to list until one is chosen, and restoring one changes nothing about where the person works.
    expect(type).toMatchObject({ needsCompany: true, changesContext: false });
    expect(type.path).toBeUndefined();
    expect(logOf(type, { id: 1, isDeleted: true }).entity).toBe('Rfq');
  });

  it('are offered to a person who may view them, and only to them', () => {
    expect(deletedTypesFor((code) => code === 'operations.activity.rfqs.rfq.view').map((type) => type.key)).toEqual(['rfqs', 'themes']);
    expect(deletedTypesFor((code) => code === 'operations.basic.suppliers.supplier.view').map((type) => type.key)).toEqual(['suppliers', 'themes']);
  });

  it('are listed by their number, with the customer beside it, and named by their number', () => {
    const type = typeOf('rfqs');

    expect(type.codeOf(rfq as unknown as DeletedRow)).toBe('RFQ-26-00001');
    expect(type.nameOf(rfq as unknown as DeletedRow)).toBe('RFQ-26-00001');
    expect(type.columns?.first).toBe('RFQ number');
    expect(type.columns?.second).toBe('Customer');
    expect(type.columns?.secondOf(rfq as unknown as DeletedRow)).toBe('SED-C001 — Acme Energy LLC');
  });

  it('say what an RFQ was when it was deleted, in the words of its own screen', () => {
    const fields = fieldsOf('rfqs', { ...rfq, lines: [{}, {}], files: [{ fileName: 'enquiry.pdf' }, { fileName: 'items.xlsx' }], modifiedAt: '2026-12-02T10:30:00Z' });

    expect(fields).toMatchObject({
      'RFQ number': 'RFQ-26-00001',
      Status: 'Returned',
      Customer: 'SED-C001 — Acme Energy LLC',
      "Customer's RFQ number": '6000158172',
      'RFQ date': '1 Dec 2026',
      Title: 'Pumps for the plant',
      'Buyer name': 'Aisha',
      'Buyer email': 'aisha@acme.test',
      Currency: 'USD',
      Incoterm: 'DAP',
      'Incoterm place': 'Abu Dhabi',
      'Ship to': 'Mussafah yard',
      Remarks: 'Urgent',
      Lines: 2,
      Files: 'enquiry.pdf, items.xlsx',
      'Created by': 'Aisha Khan',
      Branch: 'Stream Energy',
    });
    expect(fields['Created']).toContain('1 December 2026');
    expect(fields['Last changed']).toContain('2 December 2026');
  });

  it('say how many lines a row of the list has, when it does not carry them', () => {
    const fields = fieldsOf('rfqs', { ...rfq, status: 'draft', lineCount: 5, rfqDate: null, customerRfqNumber: null, title: null });

    expect(fields['Lines']).toBe(5);
    expect(fields['Status']).toBe('Draft');
    expect(fields['RFQ date']).toBeNull();
    expect(fields['Title']).toBeNull();
    expect(fields['Files']).toBeUndefined();
  });

  it('never name a supplier, whatever the RFQ carries on its lines', () => {
    const fields = fieldsOf('rfqs', {
      ...rfq,
      lines: [{ suppliers: { basis: 'item', suppliers: [{ id: 3, code: 'SED-S003', name: 'Example Supplies LLC', email: 'sales@example-supplies.test' }] } }],
    });

    const shown = JSON.stringify(Object.entries(fields));
    for (const hidden of ['Example Supplies', 'sales@example-supplies.test', 'SED-S003']) {
      expect(shown).not.toContain(hidden);
    }
  });
});
