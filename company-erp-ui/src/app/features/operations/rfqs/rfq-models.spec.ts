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
  idsOnly,
  isChangeableStatus,
  lineInputOf,
  lineRowOf,
  needsItem,
  newItemFor,
  remarkText,
  rfqStatus,
  withNewItems,
} from './rfq-models';
import type { RfqImportRemark, RfqLineDetail, RfqLineRow, RfqStatus, SupplierResolution } from './rfq-models';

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
  suppliers: { basis: 'item', suppliers: [{ id: 3, code: 'SED-S003' }] },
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
  it('holds a saved line as it is, with its item named, and its suppliers as IDs and nothing else', () => {
    const named = { ...DETAIL, suppliers: { basis: 'item', suppliers: [{ id: 3, code: 'SED-S003', name: 'Example Supplies', email: 'x@example.test' }] } } as unknown as RfqLineDetail;

    const row = lineRowOf(named);

    expect(row).toMatchObject({ id: 31, itemId: 4, itemCode: 'SED-I004', itemName: 'Hex bolt M8', newItem: null, unitCode: 'PCS', details: [{ label: 'Tag no.', value: 'P-101' }] });
    expect(row.suppliers).toEqual({ basis: 'item', suppliers: [{ id: 3, code: 'SED-S003' }] });
    expect(JSON.stringify(row)).not.toContain('Example Supplies');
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
    });
    for (const shown of ['itemCode', 'itemName', 'unitCode', 'suppliers', 'lineNumber']) {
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
    const input = lineInputOf({ ...ROW, newItem: { code: 'SED-I010', name: 'Gasket', categoryId: 7, manufacturerId: null } });

    expect(input.newItem).toEqual({ code: 'SED-I010', name: 'Gasket', categoryId: 7, manufacturerId: null });
    expect(Object.keys(input)).not.toContain('itemId');
  });

  it('keeps the details it sends apart from the row, so that changing one cannot change the other', () => {
    const input = lineInputOf(ROW);

    expect(input.details).toEqual(ROW.details);
    expect(input.details).not.toBe(ROW.details);
  });

  it('keeps only the IDs of suppliers', () => {
    const found = { basis: 'category', suppliers: [{ id: 1, code: 'A', name: 'x' }] } as unknown as SupplierResolution;

    expect(idsOnly(found)).toEqual({ basis: 'category', suppliers: [{ id: 1, code: 'A' }] });
  });
});

describe('what the screens say', () => {
  it('says where suppliers were found in the same few words everywhere', () => {
    expect(BASIS_WORDS).toEqual({ item: 'named on the item', manufacturer: "through the item's manufacturer", category: "through the item's category" });
    expect(BASIS_TITLES.item).toBe('Suppliers named on the item');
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

  it('has no remarks to group when the answer has none to give', () => {
    expect(groupRemarks({ warnings: undefined as never })).toEqual({ toCheck: [], done: [] });
  });
});

describe('asking for new items', () => {
  const line = (overrides: Partial<RfqLineRow> = {}): RfqLineRow => ({ ...ROW, ...overrides });

  it('names the item as the line is, in one line of at most 200 characters, with no ID, category or manufacturer', () => {
    expect(newItemFor({ description: '  Gasket \n 80   mm  ' })).toEqual({ code: '', name: 'Gasket 80 mm', categoryId: null, manufacturerId: null });
    expect(newItemFor({ description: 'x'.repeat(300) }).name).toHaveLength(200);
  });

  it('is needed by a line that names no item and asks for none', () => {
    expect(needsItem(line())).toBe(false);
    expect(needsItem(line({ itemId: null, itemCode: null, itemName: null }))).toBe(true);
    expect(needsItem(line({ itemId: null, newItem: { code: '', name: 'x', categoryId: null, manufacturerId: null } }))).toBe(false);
  });

  it('asks for an item for each line that needs one, and leaves the others as they are', () => {
    const had = line();
    const needs = line({ itemId: null, itemCode: null, itemName: null, description: 'Gasket' });

    const [first, second] = withNewItems([had, needs]);

    expect(first).toBe(had);
    expect(second.newItem).toEqual({ code: '', name: 'Gasket', categoryId: null, manufacturerId: null });
    expect(lineInputOf(second).newItem).toEqual({ code: '', name: 'Gasket', categoryId: null, manufacturerId: null });
    expect(Object.keys(lineInputOf(second))).not.toContain('itemId');
  });
});
