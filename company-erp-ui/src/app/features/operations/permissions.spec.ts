import { OPERATIONS_PERMISSIONS } from './permissions';

/** Every code in the table, in the order it is written. */
const codes = (): string[] => Object.values(OPERATIONS_PERMISSIONS).flatMap((group) => Object.values(group));

describe('OPERATIONS_PERMISSIONS', () => {
  it('writes the codes of the RFQ as the server does', () => {
    expect(OPERATIONS_PERMISSIONS.rfq).toMatchObject({
      view: 'operations.activity.rfqs.rfq.view',
      create: 'operations.activity.rfqs.rfq.create',
      edit: 'operations.activity.rfqs.rfq.edit',
      delete: 'operations.activity.rfqs.rfq.delete',
    });
  });

  it('writes the codes of a supplier\'s quotation as the server does, with those of the printed list', () => {
    const page = 'operations.activity.supplier-quotations.supplier-quotation';
    expect(OPERATIONS_PERMISSIONS.supplierQuotation).toEqual({
      view: `${page}.view`,
      create: `${page}.create`,
      edit: `${page}.edit`,
      delete: `${page}.delete`,
      restore: `${page}.restore`,
      export: `${page}.export`,
      print: `${page}.print`,
    });
  });

  it('writes the codes of a price comparison as the server does, with those of the printed list', () => {
    const page = 'operations.activity.price-comparisons.price-comparison';
    expect(OPERATIONS_PERMISSIONS.priceComparison).toEqual({
      view: `${page}.view`,
      create: `${page}.create`,
      edit: `${page}.edit`,
      delete: `${page}.delete`,
      restore: `${page}.restore`,
      export: `${page}.export`,
      print: `${page}.print`,
    });
  });

  it('writes the codes of a proposal as the server does, with those that send it, end it and open it again', () => {
    const page = 'operations.activity.proposals.proposal';
    expect(OPERATIONS_PERMISSIONS.proposal).toEqual({
      view: `${page}.view`,
      create: `${page}.create`,
      edit: `${page}.edit`,
      delete: `${page}.delete`,
      restore: `${page}.restore`,
      send: `${page}.send`,
      finalise: `${page}.finalise`,
      reopen: `${page}.reopen`,
      export: `${page}.export`,
      print: `${page}.print`,
    });
  });

  it('writes the codes of a cost sheet as the server does, with those of the printed list, and those of the charge types', () => {
    const page = 'operations.activity.cost-sheets.cost-sheet';
    expect(OPERATIONS_PERMISSIONS.costSheet).toEqual({
      view: `${page}.view`,
      create: `${page}.create`,
      edit: `${page}.edit`,
      delete: `${page}.delete`,
      restore: `${page}.restore`,
      export: `${page}.export`,
      print: `${page}.print`,
    });
    expect(OPERATIONS_PERMISSIONS.chargeType).toMatchObject({
      view: 'operations.basic.charge-types.charge-type.view',
      restore: 'operations.basic.charge-types.charge-type.restore',
    });
  });

  it('has a right of its own for the principal\'s documents, beside the RFQ\'s: to see them and to change them (docs/adr/0059)', () => {
    expect(OPERATIONS_PERMISSIONS.principalDocuments).toEqual({
      view: 'operations.activity.rfqs.principal-documents.view',
      edit: 'operations.activity.rfqs.principal-documents.edit',
    });
    // It is a page of the RFQ's menu, not one of the RFQ's own actions: holding the RFQ's rights does not say it.
    expect(Object.values(OPERATIONS_PERMISSIONS.rfq)).not.toContain(OPERATIONS_PERMISSIONS.principalDocuments.view);
  });

  it('has only codes that are lower case, with dots, and each only once', () => {
    const all = codes();

    expect(all.every((code) => /^[a-z]+(\.[a-z-]+)+$/.test(code))).toBe(true);
    expect(new Set(all).size).toBe(all.length);
  });
});
