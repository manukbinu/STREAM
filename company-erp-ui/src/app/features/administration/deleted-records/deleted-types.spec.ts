import { DELETED_TYPES, deletedTypesFor, logOf, type DeletedRow, type DeletedType } from './deleted-types';

const typeOf = (key: string) => DELETED_TYPES.find((type) => type.key === key) as DeletedType;
const country = (code: string | null) => (code === 'DE' ? 'Germany' : (code ?? ''));
const fieldsOf = (key: string, row: object) => Object.fromEntries(typeOf(key).fieldsOf({ id: 1, isDeleted: true, ...row } as DeletedRow, { countryName: country }));

describe('the records of Procurement that can be brought back', () => {
  it.each([
    ['items', 'Items', 'item', 'Item', 'procurement.basic.items.item'],
    ['product-groups', 'Item groups', 'item group', 'ProductGroup', 'procurement.basic.product-groups.product-group'],
    ['units-of-measure', 'Units of measure', 'unit of measure', 'UnitOfMeasure', 'procurement.basic.units-of-measure.unit-of-measure'],
    ['product-certificates', 'Product certificates', 'product certificate', 'ProductCertificate', 'procurement.basic.product-certificates.product-certificate'],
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

    // The RFQs, what suppliers answer to them, how the answers compare and what the customer is asked are the last of Operations' own.
    expect(keys.slice(keys.indexOf('rfqs'), keys.indexOf('themes') + 1)).toEqual(['rfqs', 'supplier-quotations', 'price-comparisons', 'cost-sheets', 'proposals', 'items', 'product-groups', 'units-of-measure', 'product-certificates', 'themes']);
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

describe('the supplier quotations that can be brought back', () => {
  const quotation = {
    number: 'SQ-26-00001',
    rfqNumber: 'RFQ-26-00001',
    supplierCode: 'SED-S003',
    supplierName: 'Example Supplies LLC',
    status: 'revision_asked',
    latestRevision: 2,
    receivedAt: '2026-12-14T08:15:00Z',
    itemCount: 4,
    createdAt: '2026-12-14T08:16:00Z',
    createdByName: null,
    branchName: 'Stream Energy',
  };

  it('are asked of the Operations module, by the name the activity log knows them by, under the permissions of their own page', () => {
    const type = typeOf('supplier-quotations');

    expect(type).toMatchObject({ module: 'operations', plural: 'Supplier quotations', noun: 'supplier quotation', entity: 'SupplierQuotation', needsCompany: true, changesContext: false });
    expect(type.permissions).toEqual({
      view: 'operations.activity.supplier-quotations.supplier-quotation.view',
      restore: 'operations.activity.supplier-quotations.supplier-quotation.restore',
    });
    expect(deletedTypesFor((code) => code === type.permissions.view).map((each) => each.key)).toEqual(['supplier-quotations', 'themes']);
  });

  it('are listed by their number, with the RFQ and the supplier beside it', () => {
    const type = typeOf('supplier-quotations');

    expect(type.codeOf(quotation as unknown as DeletedRow)).toBe('SQ-26-00001');
    expect(type.nameOf(quotation as unknown as DeletedRow)).toBe('SQ-26-00001');
    expect(type.columns).toMatchObject({ first: 'Quotation number', second: 'RFQ and supplier' });
    expect(type.columns?.secondOf(quotation as unknown as DeletedRow)).toBe('RFQ-26-00001 — SED-S003 · Example Supplies LLC');
    expect(type.columns?.secondOf({ ...quotation, supplierCode: null, supplierName: null } as unknown as DeletedRow)).toBe('RFQ-26-00001 — To be chosen');
  });

  it('say what one was when it was deleted, in the words of its own screen', () => {
    const fields = fieldsOf('supplier-quotations', {
      ...quotation,
      versions: [{ lines: [{}, {}, {}, {}] }, { lines: [{}, {}, {}] }],
      mails: [{ fromAddress: 'sales@example-supplies.test' }],
      files: [{ fileName: 'quotation.xlsx' }, { fileName: 'terms.pdf' }],
    });

    expect(fields).toMatchObject({
      'Quotation number': 'SQ-26-00001',
      RFQ: 'RFQ-26-00001',
      Supplier: 'SED-S003 · Example Supplies LLC',
      Status: 'Revision asked',
      Version: 'Revision 2',
      Items: 3,
      Mails: 1,
      Files: 'quotation.xlsx, terms.pdf',
      'Created by': 'From a mail',
      Branch: 'Stream Energy',
    });
    expect(fields['Received']).toContain('14 December 2026');
    // The address a mail came from is on the quotation's own window and nowhere else.
    expect(JSON.stringify(Object.entries(fields))).not.toContain('sales@example-supplies.test');
  });

  it('say how many items a row of the list has, and who added one by hand', () => {
    const fields = fieldsOf('supplier-quotations', { ...quotation, status: 'new', latestRevision: 0, receivedAt: null, createdByName: 'Aisha Khan' });

    expect(fields).toMatchObject({ Status: 'New', Version: 'Original', Items: 4, 'Created by': 'Aisha Khan', Received: null });
  });
});

describe('the price comparisons that can be brought back', () => {
  const comparison = {
    number: 'PC-26-00001',
    revision: 0,
    rfqNumber: 'RFQ-26-00001',
    rfqTitle: 'Gaskets, valves and bolts',
    customerCode: 'SED-C001',
    customerName: 'Example Gas Operations',
    status: 'completed',
    createdAt: '2026-12-22T09:41:00Z',
    createdByName: 'Ada Lovelace',
    completedAt: '2026-12-23T08:15:00Z',
    branchName: 'Stream Energy',
  };
  const figures = { itemCount: 9, offeredCount: 8, selectedTotal: 2430, currency: 'USD', decimals: 2 };

  it('are asked of the Operations module, by the name the activity log knows them by, under the permissions of their own page', () => {
    const type = typeOf('price-comparisons');

    expect(type).toMatchObject({ module: 'operations', plural: 'Price comparisons', noun: 'price comparison', entity: 'PriceComparison', needsCompany: true, changesContext: false });
    expect(type.permissions).toEqual({
      view: 'operations.activity.price-comparisons.price-comparison.view',
      restore: 'operations.activity.price-comparisons.price-comparison.restore',
    });
    expect(deletedTypesFor((code) => code === type.permissions.view).map((each) => each.key)).toEqual(['price-comparisons', 'themes']);
  });

  it('are listed by their number, with the RFQ and the customer beside it', () => {
    const type = typeOf('price-comparisons');
    const row = { ...comparison, ...figures } as unknown as DeletedRow;

    expect(type.codeOf(row)).toBe('PC-26-00001');
    expect(type.nameOf(row)).toBe('PC-26-00001');
    expect(type.columns).toMatchObject({ first: 'Comparison number', second: 'RFQ and customer' });
    expect(type.columns?.secondOf(row)).toBe('RFQ-26-00001 — Example Gas Operations');
  });

  it('say what one was when it was deleted, whether it is a row of the list or the whole of it, and name no supplier', () => {
    const row = fieldsOf('price-comparisons', { ...comparison, ...figures });
    const whole = fieldsOf('price-comparisons', { ...comparison, figures: { ...figures, suppliers: [{ code: 'SED-S003', name: 'Example Supplies LLC' }] } });

    expect(row).toMatchObject({
      'Comparison number': 'PC-26-00001',
      RFQ: 'RFQ-26-00001',
      'RFQ title': 'Gaskets, valves and bolts',
      Customer: 'SED-C001 — Example Gas Operations',
      Status: 'Completed',
      Version: 'Original',
      'Items priced': '8 of 9',
      'Selected total': 'USD 2,430.00',
      'Created by': 'Ada Lovelace',
      Branch: 'Stream Energy',
    });
    expect(row['Completed']).toContain('23 December 2026');
    expect(whole).toEqual(row);
    expect(JSON.stringify(Object.entries(whole))).not.toMatch(/SED-S003|Example Supplies/);
  });

  it('have no total while the currency was still to be chosen, and the decimals of the currency when it was', () => {
    const draft = { ...comparison, status: 'draft', revision: 2, completedAt: null };

    expect(fieldsOf('price-comparisons', { ...draft, ...figures, currency: null, selectedTotal: null })).toMatchObject({ Status: 'Draft', Version: 'Revision 2', 'Selected total': null, Completed: null });
    expect(fieldsOf('price-comparisons', { ...draft, ...figures, currency: 'JPY', decimals: 0, selectedTotal: 48900 })).toMatchObject({ 'Selected total': 'JPY 48,900' });
  });
});

describe('the cost sheets that can be brought back', () => {
  const sheet = {
    number: 'CS-26-00001',
    revision: 0,
    rfqNumber: 'RFQ-26-00001',
    rfqTitle: 'Gaskets, valves and bolts',
    customerCode: 'SED-C001',
    customerName: 'Example Gas Operations',
    status: 'returned',
    createdAt: '2026-12-22T09:41:00Z',
    createdByName: 'Ada Lovelace',
    branchName: 'Stream Energy',
  };
  const figures = { itemCount: 9, offeredCount: 8, cost: 2430, charges: 243, profit: 267.3, total: 2940.3, currency: 'USD', decimals: 2 };

  it('are asked of the Operations module, by the name the activity log knows them by, under the permissions of their own page', () => {
    const type = typeOf('cost-sheets');

    expect(type).toMatchObject({ module: 'operations', plural: 'Cost sheets', noun: 'cost sheet', entity: 'CostSheet', needsCompany: true, changesContext: false });
    expect(type.permissions).toEqual({ view: 'operations.activity.cost-sheets.cost-sheet.view', restore: 'operations.activity.cost-sheets.cost-sheet.restore' });
    expect(deletedTypesFor((code) => code === type.permissions.view).map((each) => each.key)).toEqual(['cost-sheets', 'themes']);
  });

  it('are listed by their number, with the RFQ and the customer beside it', () => {
    const type = typeOf('cost-sheets');
    const row = { ...sheet, ...figures } as unknown as DeletedRow;

    expect(type.codeOf(row)).toBe('CS-26-00001');
    expect(type.nameOf(row)).toBe('CS-26-00001');
    expect(type.columns).toMatchObject({ first: 'Cost sheet number', second: 'RFQ and customer' });
    expect(type.columns?.secondOf(row)).toBe('RFQ-26-00001 — Example Gas Operations');
  });

  it('say what one was when it was deleted, whether it is a row of the list or the whole of it, and neither a cost nor the profit', () => {
    const row = fieldsOf('cost-sheets', { ...sheet, ...figures });
    const whole = fieldsOf('cost-sheets', { ...sheet, figures: { ...figures, profitPercent: 10, items: [{ supplierCode: 'SED-S003', supplierName: 'Example Supplies LLC' }] } });

    expect(row).toMatchObject({
      'Cost sheet number': 'CS-26-00001',
      RFQ: 'RFQ-26-00001',
      'RFQ title': 'Gaskets, valves and bolts',
      Customer: 'SED-C001 — Example Gas Operations',
      Status: 'Returned',
      Version: 'Original',
      'Items with a price': '8 of 9',
      'Created by': 'Ada Lovelace',
      Branch: 'Stream Energy',
    });
    expect(whole).toEqual(row);
    expect(JSON.stringify(Object.entries(whole))).not.toMatch(/2,?430|243|267|2,?940|SED-S003|Example Supplies/);
  });

  it('say which version it was and where it stood, in the words of its own screen', () => {
    expect(fieldsOf('cost-sheets', { ...sheet, ...figures, status: 'submitted', revision: 2 })).toMatchObject({ Status: 'Waiting for approval', Version: 'Revision 2' });
    expect(fieldsOf('cost-sheets', { ...sheet, status: 'draft' })).toMatchObject({ Status: 'Draft', 'Items with a price': null });
  });
});

describe('the deleted proposals', () => {
  const proposal = {
    id: 9,
    number: 'PRP-26-00001',
    rfqNumber: 'RFQ-26-00001',
    rfqTitle: null,
    customerCode: 'SED-C001',
    customerName: 'Example Gas Operations',
    customerRfqNumber: '6000012345',
    status: 'draft',
    createdAt: '2026-12-22T09:00:00Z',
    createdByName: 'Ada Example',
    branchName: 'Head Office',
  };

  it('are asked of the Operations module under the permissions of their own page, and say no amount', () => {
    const type = typeOf('proposals');
    expect(type).toMatchObject({ module: 'operations', noun: 'proposal', entity: 'Proposal', needsCompany: true });
    expect(type.permissions).toEqual({ view: 'operations.activity.proposals.proposal.view', restore: 'operations.activity.proposals.proposal.restore' });

    const fields = fieldsOf('proposals', { ...proposal, revision: 0, total: 2940.3 });
    expect(fields).toMatchObject({ 'Proposal number': 'PRP-26-00001', "Customer's RFQ number": '6000012345', Version: 'Original' });
    expect(JSON.stringify(fields)).not.toContain('2940');
  });

  it('say the version of a row and of the whole of one', () => {
    expect(fieldsOf('proposals', { ...proposal, revision: 2 })).toMatchObject({ Version: 'Revision 2' });
    expect(fieldsOf('proposals', { ...proposal, latestRevision: 1 })).toMatchObject({ Version: 'Revision 1' });
  });
});
