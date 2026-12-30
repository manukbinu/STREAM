import {
  BASIS_TITLES,
  BASIS_WORDS,
  MAX_DETAILS,
  MAX_FILES,
  MAX_LINES,
  RFQ_SORT_KEYS,
  RFQ_STATUS_LABELS,
  canChange,
  formatQuantity,
  groupRemarks,
  namesOnly,
  isChangeableStatus,
  lineInputOf,
  lineRowOf,
  lineWords,
  missingItems,
  needsItem,
  newItemFor,
  newItemRequestOf,
  remarkText,
  rfqStatus,
  rfqUpdateWithItems,
  withNewItems,
} from './rfq-models';
import { EMPTY_BID } from './rfq-bid-models';
import type { RfqDetail, RfqImportRemark, RfqLineDetail, RfqLineRow, RfqStatus, SupplierResolution } from './rfq-models';

const DETAIL: RfqLineDetail = {
  id: 31,
  lineNumber: 1,
  customerLineReference: '10',
  itemId: 4,
  itemCode: 'SED-I004',
  itemName: 'Hex bolt M8',
  customerMaterialNumber: 'AE-100',
  description: 'Hex bolt M8 x 40',
  quantity: 12.5,
  unitId: 2,
  unitCode: 'PCS',
  unitName: 'Pieces',
  requiredDate: '2026-12-15',
  specification: 'Stainless steel.',
  manufacturerName: 'Acme Fasteners',
  partNumber: 'AF-100',
  details: [{ label: 'Tag no.', value: 'P-101' }],
  certificates: [{ id: 1, code: 'CE', name: 'CE marking' }],
  suppliers: { basis: 'item', suppliers: [{ id: 3, code: 'SED-S003', name: 'Example Supplies' }] },
};

const ROW: RfqLineRow = lineRowOf(DETAIL);

describe('rfqStatus', () => {
  it.each([
    ['draft', 'Draft', 'neutral'],
    ['submitted', 'Waiting for approval', 'info'],
    ['returned', 'Returned', 'warning'],
    ['approved', 'Approved', 'success'],
    ['sent', 'Sent to suppliers', 'info'],
  ] as const)('says %s as "%s", in the tone %s', (status, label, tone) => {
    expect(rfqStatus({ status, isDeleted: false })).toEqual({ label, tone });
    expect(RFQ_STATUS_LABELS[status]).toBe(label);
  });

  it('says a deleted RFQ is deleted, whatever it was', () => {
    for (const status of ['draft', 'sent'] as RfqStatus[]) {
      expect(rfqStatus({ status, isDeleted: true })).toEqual({ label: 'Deleted', tone: 'neutral' });
    }
  });

  it('shows a status it does not know as the server wrote it, and not blank', () => {
    expect(rfqStatus({ status: 'cancelled' as RfqStatus, isDeleted: false })).toEqual({ label: 'Cancelled', tone: 'neutral' });
  });
});

describe('what can be changed', () => {
  it('is a draft or a returned RFQ, and nothing else', () => {
    expect(['draft', 'submitted', 'returned', 'approved', 'sent'].filter((status) => isChangeableStatus(status as RfqStatus))).toEqual(['draft', 'returned']);
  });

  it('is what the server says can be, and never one that is deleted', () => {
    expect(canChange({ isChangeable: true, isDeleted: false })).toBe(true);
    expect(canChange({ isChangeable: false, isDeleted: false })).toBe(false);
    expect(canChange({ isChangeable: true, isDeleted: true })).toBe(false);
  });
});

describe('the lines', () => {
  it('holds a saved line as it is, with its item named, and its suppliers by ID and name and nothing else', () => {
    const named = { ...DETAIL, suppliers: { basis: 'item', suppliers: [{ id: 3, code: 'SED-S003', name: 'Example Supplies', email: 'x@example.test' }] } } as unknown as RfqLineDetail;

    const row = lineRowOf(named);

    expect(row).toMatchObject({ id: 31, itemId: 4, itemCode: 'SED-I004', itemName: 'Hex bolt M8', newItem: null, unitCode: 'PCS', details: [{ label: 'Tag no.', value: 'P-101' }] });
    expect(row.suppliers).toEqual({ basis: 'item', suppliers: [{ id: 3, code: 'SED-S003', name: 'Example Supplies' }] });
    expect(JSON.stringify(row)).not.toContain('x@example.test');
    // The line's place is where it is in the list, so there is no number of its own.
    expect(Object.keys(row)).not.toContain('lineNumber');
  });

  it('has no suppliers for a line that has no item', () => {
    expect(lineRowOf({ ...DETAIL, itemId: null, itemCode: null, itemName: null, suppliers: null }).suppliers).toBeNull();
  });

  it('sends a line as the server takes it: its id and its item by id, and nothing that is only for the screen', () => {
    const input = lineInputOf(ROW);

    expect(input).toEqual({
      id: 31,
      customerLineReference: '10',
      itemId: 4,
      customerMaterialNumber: 'AE-100',
      description: 'Hex bolt M8 x 40',
      quantity: 12.5,
      unitId: 2,
      requiredDate: '2026-12-15',
      specification: 'Stainless steel.',
      manufacturerName: 'Acme Fasteners',
      partNumber: 'AF-100',
      details: [{ label: 'Tag no.', value: 'P-101' }],
      certificateIds: [1],
    });
    for (const shown of ['itemCode', 'itemName', 'unitCode', 'suppliers', 'certificates', 'lineNumber']) {
      expect(Object.keys(input)).not.toContain(shown);
    }
  });

  it('sends a line that is new without an id, and a line with no item without one', () => {
    const input = lineInputOf({ ...ROW, id: null, itemId: null, itemCode: null, itemName: null, suppliers: null });

    for (const absent of ['id', 'itemId', 'newItem']) {
      expect(Object.keys(input)).not.toContain(absent);
    }
  });

  it('asks for a new item with the line, and then names no item: never both', () => {
    const input = lineInputOf({ ...ROW, newItem: { code: 'SED-I010', name: 'Gasket', productGroupId: 7, manufacturerId: null } });

    expect(input.newItem).toEqual({ code: 'SED-I010', name: 'Gasket', productGroupId: 7, manufacturerId: null });
    expect(Object.keys(input)).not.toContain('itemId');
  });

  it('keeps the details it sends apart from the row, so that changing one cannot change the other', () => {
    const input = lineInputOf(ROW);

    expect(input.details).toEqual(ROW.details);
    expect(input.details).not.toBe(ROW.details);
  });

  it('does not keep which of the suppliers are the item\'s own manufacturers: the screens only say who is asked', () => {
    const found: SupplierResolution = { basis: 'manufacturer_self', suppliers: [{ id: 5, code: 'SED-V921', name: 'Northwind Controls' }], manufacturerSupplierIds: [5] };

    expect(namesOnly(found)).toEqual({ basis: 'manufacturer_self', suppliers: [{ id: 5, code: 'SED-V921', name: 'Northwind Controls' }] });
    expect(namesOnly(found)).not.toHaveProperty('manufacturerSupplierIds');
  });

  it('keeps only the IDs and names of suppliers', () => {
    const found = { basis: 'several', suppliers: [{ id: 1, code: 'A', name: 'x', email: 'x@example.test', phone: '02 555 0100' }] } as unknown as SupplierResolution;

    expect(namesOnly(found)).toEqual({ basis: 'several', suppliers: [{ id: 1, code: 'A', name: 'x' }] });
  });
});

describe('what the screens say', () => {
  it('says where suppliers were found in the same few words everywhere', () => {
    expect(BASIS_WORDS).toEqual({
      item: 'named on the item',
      manufacturer: 'through the manufacturer',
      manufacturer_self: 'the manufacturer itself',
      document: "named in the customer's document",
      several: 'through the manufacturer, the item or the document',
    });
    expect(BASIS_TITLES.item).toBe('Suppliers named on the item');
    expect(BASIS_TITLES.manufacturer_self).toBe('The manufacturer itself');
  });

  it('writes a quantity with up to three decimals, and groups its thousands', () => {
    expect(formatQuantity(12.5)).toBe('12.5');
    expect(formatQuantity(1500)).toBe('1,500');
    expect(formatQuantity(0.1234)).toBe('0.123');
    expect(formatQuantity(3)).toBe('3');
  });

  it('is sorted by what the server sorts by: not by the customer, nor by the lines', () => {
    expect([...RFQ_SORT_KEYS]).toEqual(['number', 'title', 'status', 'createdby', 'createdat']);
  });

  it('holds an RFQ to the limits the server does', () => {
    expect([MAX_LINES, MAX_FILES, MAX_DETAILS]).toEqual([500, 20, 30]);
  });
});

describe('the remarks of a reading', () => {
  const remark = (severity: RfqImportRemark['severity'], message: string, line: number | null = null, code = 'x'): RfqImportRemark => ({ code, severity, message, line });

  it('names the line a remark is about, once', () => {
    expect(remarkText(remark('warning', 'The unit is missing.', 3))).toBe('Line 3: The unit is missing.');
    expect(remarkText(remark('warning', 'Line 3 has no unit. Choose one.', 3))).toBe('Line 3 has no unit. Choose one.');
    expect(remarkText(remark('check', 'line 3: the spec was cut.', 3))).toBe('line 3: the spec was cut.');
    // Line 30 is not line 3.
    expect(remarkText(remark('warning', 'Line 30 has no unit.', 3))).toBe('Line 3: Line 30 has no unit.');
  });

  it('says a remark that is about no line as it is', () => {
    expect(remarkText(remark('check', 'The title was taken from a file name.'))).toBe('The title was taken from a file name.');
  });

  it('groups what is to be checked, the warnings first, and what was done, each in the order it came', () => {
    const groups = groupRemarks({
      warnings: [remark('check', 'a'), remark('info', 'b'), remark('warning', 'c'), remark('check', 'd'), remark('warning', 'e'), remark('info', 'f')],
    });

    expect(groups.toCheck.map((each) => each.message)).toEqual(['c', 'e', 'a', 'd']);
    expect(groups.done.map((each) => each.message)).toEqual(['b', 'f']);
  });

  it('groups what the AI reader says among the checks, whatever its code, and says its line where it has one', () => {
    const ai = [
      remark('check', 'The files were read by an AI reader.', null, 'ai_read.reader'),
      remark('check', 'Not in the file.', 2, 'ai_read.not_in_file'),
      remark('check', 'Reworded.', 4, 'ai_read.wording'),
      remark('check', 'A note from the customer.', null, 'ai_read.note'),
    ];

    const groups = groupRemarks({ warnings: ai });

    expect(groups.toCheck.map((each) => each.code)).toEqual(['ai_read.reader', 'ai_read.not_in_file', 'ai_read.wording', 'ai_read.note']);
    expect(groups.done).toEqual([]);
    expect(groups.toCheck.map((each) => remarkText(each))).toEqual(['The files were read by an AI reader.', 'Line 2: Not in the file.', 'Line 4: Reworded.', 'A note from the customer.']);
  });

  it('leaves out what the reading said of the lines that had no item, which the window\'s own list of what is missing says as it is now', () => {
    const remarks: RfqImportRemark[] = [
      { code: 'rfq_import.items_missing', severity: 'warning', message: 'Lines 3, 7 and 9 have no item yet.', line: null },
      { code: 'rfq_import.unit_unknown', severity: 'warning', message: 'Line 2: the unit is not one of yours.', line: 2 },
    ];

    const { toCheck, done } = groupRemarks({ warnings: remarks });

    expect(toCheck.map((remark) => remark.code)).toEqual(['rfq_import.unit_unknown']);
    expect(done).toEqual([]);
  });

  it('has no remarks to group when the answer has none to give', () => {
    expect(groupRemarks({ warnings: undefined as never })).toEqual({ toCheck: [], done: [] });
  });
});

describe('asking for new items', () => {
  const line = (overrides: Partial<RfqLineRow> = {}): RfqLineRow => ({ ...ROW, ...overrides });

  it('names the item as the line is, in one line of at most 200 characters, with no ID, group or manufacturer', () => {
    expect(newItemFor({ description: '  Gasket \n 80   mm  ' })).toEqual({ code: '', name: 'Gasket 80 mm', productGroupId: null, manufacturerId: null });
    expect(newItemFor({ description: 'x'.repeat(300) }).name).toHaveLength(200);
  });

  it('is needed by a line that names no item and asks for none', () => {
    expect(needsItem(line())).toBe(false);
    expect(needsItem(line({ itemId: null, itemCode: null, itemName: null }))).toBe(true);
    expect(needsItem(line({ itemId: null, newItem: { code: '', name: 'x', productGroupId: null, manufacturerId: null } }))).toBe(false);
  });

  it('asks for an item for each line that needs one, and leaves the others as they are', () => {
    const had = line();
    const needs = line({ itemId: null, itemCode: null, itemName: null, description: 'Gasket' });

    const [first, second] = withNewItems([had, needs]);

    expect(first).toBe(had);
    expect(second.newItem).toEqual({ code: '', name: 'Gasket', productGroupId: null, manufacturerId: null });
    expect(lineInputOf(second).newItem).toEqual({ code: '', name: 'Gasket', productGroupId: null, manufacturerId: null });
    expect(Object.keys(lineInputOf(second))).not.toContain('itemId');
  });
});

describe('the items an import has to make', () => {
  /** A line the files gave that has no item yet. */
  const bare = (id: number, overrides: Partial<RfqLineDetail> = {}): RfqLineDetail => ({
    ...DETAIL,
    id,
    lineNumber: id,
    itemId: null,
    itemCode: null,
    itemName: null,
    suppliers: null,
    customerMaterialNumber: `M-${id}`,
    description: `Short text ${id}`,
    specification: `Specification ${id}`,
    manufacturerName: 'COMEM S.p.A.: ITALY',
    partNumber: `PN-${id}`,
    ...overrides,
  });
  const RFQ = { number: 'RFQ-26-00001', customerId: 11, customerCode: 'SED-C001', customerName: 'Acme Energy LLC', customerRfqNumber: '6000158172' };

  describe('which ones', () => {
    it('is one for each line that has no item, in the order the lines come', () => {
      expect(missingItems([bare(1), bare(2), bare(3)]).map((one) => one.lines.map((line) => line.id))).toEqual([[1], [2], [3]]);
    });

    it('is none for a line that has its item', () => {
      expect(missingItems([DETAIL])).toEqual([]);
      expect(missingItems([bare(1), DETAIL, bare(3)]).map((one) => one.lines.map((line) => line.id))).toEqual([[1], [3]]);
    });

    it('is none when there are no lines', () => {
      expect(missingItems([])).toEqual([]);
    });

    it('is one for the lines that give the customer\'s same number for the item, however it is written', () => {
      const found = missingItems([bare(1, { customerMaterialNumber: '120013 a' }), bare(2), bare(3, { customerMaterialNumber: '  120013   A ' })]);

      expect(found.map((one) => one.lines.map((line) => line.id))).toEqual([[1, 3], [2]]);
    });

    it('is one for the lines that give no customer number but the same manufacturer and part number, however they are written', () => {
      const none = { customerMaterialNumber: null };
      const found = missingItems([
        bare(1, { ...none, manufacturerName: 'Comem', partNumber: 'ec2da' }),
        bare(2, { ...none, manufacturerName: 'COMEM', partNumber: 'EC2DA' }),
        bare(3, { ...none, manufacturerName: 'COMEM', partNumber: 'OTHER' }),
      ]);

      expect(found.map((one) => one.lines.map((line) => line.id))).toEqual([[1, 2], [3]]);
    });

    it('is one for each line that says nothing to tell it from another', () => {
      const nothing = { customerMaterialNumber: null, manufacturerName: null, partNumber: null };

      expect(missingItems([bare(1, nothing), bare(2, nothing)]).map((one) => one.lines.length)).toEqual([1, 1]);
    });

    it('does not make one item of lines that have a customer number each, whatever else they share', () => {
      expect(missingItems([bare(1, { partNumber: 'SAME' }), bare(2, { partNumber: 'SAME' })])).toHaveLength(2);
    });
  });

  describe('lineWords', () => {
    it('names one line, two lines and more', () => {
      expect(lineWords([3])).toBe('line 3');
      expect(lineWords([3, 7])).toBe('lines 3 and 7');
      expect(lineWords([3, 7, 9])).toBe('lines 3, 7 and 9');
    });
  });

  describe('what the window starts with', () => {
    it('is what the first of the lines says of the item, and the number the RFQ\'s customer calls it by', () => {
      expect(newItemRequestOf({ lines: [bare(3)] }, RFQ, 2, 5)).toEqual({
        title: 'Add item 2 of 5',
        description: "For line 3 of the customer's RFQ 6000158172. Fill in what is missing, then save.",
        name: 'Short text 3',
        specification: 'Specification 3',
        unitId: 2,
        manufacturerId: null,
        manufacturerName: 'COMEM S.p.A.: ITALY',
        manufacturerPartNumber: 'PN-3',
        customerNumber: { customerId: 11, customerCode: 'SED-C001', customerName: 'Acme Energy LLC', materialNumber: 'M-3' },
      });
    });

    it('starts with the manufacturer the server found for the line', () => {
      expect(newItemRequestOf({ lines: [bare(1, { manufacturerId: 6 })] }, RFQ, 1, 1)).toMatchObject({ manufacturerId: 6, manufacturerName: 'COMEM S.p.A.: ITALY' });
    });

    it('is called "Add item" when there is only one', () => {
      expect(newItemRequestOf({ lines: [bare(1)] }, RFQ, 1, 1).title).toBe('Add item');
    });

    it('names every line that asks for the item', () => {
      expect(newItemRequestOf({ lines: [bare(1), bare(4)] }, RFQ, 1, 3).description).toContain('lines 1 and 4');
    });

    it('names the RFQ by its own number when the customer gave none', () => {
      expect(newItemRequestOf({ lines: [bare(1)] }, { ...RFQ, customerRfqNumber: null }, 1, 1).description).toBe('For line 1 of RFQ RFQ-26-00001. Fill in what is missing, then save.');
    });

    it('names the item as the line is, in one line of at most 200 characters', () => {
      const long = `${'Gauge  '.repeat(60)}`;

      const { name } = newItemRequestOf({ lines: [bare(1, { description: long })] }, RFQ, 1, 1);

      expect(name.length).toBeLessThanOrEqual(200);
      expect(name).not.toMatch(/\s{2}/);
    });

    it('has no customer number to give when the line has none, or only blanks', () => {
      expect(newItemRequestOf({ lines: [bare(1, { customerMaterialNumber: null })] }, RFQ, 1, 1).customerNumber).toBeNull();
      expect(newItemRequestOf({ lines: [bare(1, { customerMaterialNumber: '   ' })] }, RFQ, 1, 1).customerNumber).toBeNull();
    });

    it('has no manufacturer to start with when the server found none, or said nothing', () => {
      expect(newItemRequestOf({ lines: [bare(1, { manufacturerId: null })] }, RFQ, 1, 1).manufacturerId).toBeNull();
      expect(newItemRequestOf({ lines: [{ ...bare(1), manufacturerId: undefined }] }, RFQ, 1, 1).manufacturerId).toBeNull();
    });
  });

  describe('saving the RFQ with the items named', () => {
    const FULL: RfqDetail = {
      id: 77,
      number: 'RFQ-26-00001',
      status: 'draft',
      isChangeable: true,
      customerId: 11,
      customerCode: 'SED-C001',
      customerName: 'Acme Energy LLC',
      customerRfqNumber: '6000158172',
      rfqDate: '2026-11-27',
      title: 'Transformers',
      buyerName: 'A. Buyer',
      buyerEmail: 'buyer@example.test',
      currency: 'USD',
      incoterm: 'DDU',
      incotermPlace: 'Micco Store',
      shipTo: 'Micco',
      remarks: 'Urgent',
      createdByName: 'Aisha Khan',
      approverRoleName: null,
      returnReason: null,
      statusChangedAt: null,
      statusChangedByName: null,
      canApprove: false,
      submitProblems: ['Line 1 has no item.'],
      lines: [bare(1), DETAIL, bare(3)],
      files: [{ id: 9, fileName: 'rfq.pdf', contentType: 'application/pdf', size: 100 }],
      import: null,
      bid: EMPTY_BID,
      branchId: 5,
      branchName: 'Stream Energy',
      isDeleted: false,
      createdAt: '2026-12-13T09:00:00Z',
      modifiedAt: null,
      version: 4,
    };

    it('sends the RFQ as it is, with the version it was read at, and leaves the files to the server', () => {
      const input = rfqUpdateWithItems(FULL, new Map());

      expect(input).toMatchObject({
        customerId: 11,
        customerRfqNumber: '6000158172',
        rfqDate: '2026-11-27',
        title: 'Transformers',
        buyerName: 'A. Buyer',
        buyerEmail: 'buyer@example.test',
        currency: 'USD',
        incoterm: 'DDU',
        incotermPlace: 'Micco Store',
        shipTo: 'Micco',
        remarks: 'Urgent',
        version: 4,
      });
      expect(input).not.toHaveProperty('fileIds');
    });

    it('sends the lines in their order with their ids, each as it is when it was given no item', () => {
      const input = rfqUpdateWithItems(FULL, new Map());

      expect(input.lines?.map((line) => line.id)).toEqual([1, 31, 3]);
      expect(input.lines?.map((line) => line.itemId)).toEqual([undefined, 4, undefined]);
      expect(input.lines?.[0]).toEqual(lineInputOf(lineRowOf(bare(1))));
    });

    it('names the item that was made on the line it was made for, and asks for no new item', () => {
      const input = rfqUpdateWithItems(FULL, new Map([[1, { id: 101, code: 'ITM-00001', name: 'Short text 1' }]]));

      expect(input.lines?.map((line) => line.itemId)).toEqual([101, 4, undefined]);
      expect(input.lines?.every((line) => line.newItem === undefined)).toBe(true);
    });

    it('names one item on every line that asked for it', () => {
      const item = { id: 101, code: 'ITM-00001', name: 'Short text 1' };

      const input = rfqUpdateWithItems(FULL, new Map([[1, item], [3, item]]));

      expect(input.lines?.map((line) => line.itemId)).toEqual([101, 4, 101]);
    });

    it('keeps what the line said apart from its item: the quantity, the unit, the date and the details', () => {
      const input = rfqUpdateWithItems({ ...FULL, lines: [bare(1)] }, new Map([[1, { id: 101, code: 'ITM-00001', name: 'Short text 1' }]]));

      expect(input.lines?.[0]).toMatchObject({ id: 1, description: 'Short text 1', quantity: 12.5, unitId: 2, requiredDate: '2026-12-15', customerMaterialNumber: 'M-1', details: [{ label: 'Tag no.', value: 'P-101' }] });
    });
  });
});
