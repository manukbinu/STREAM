import { humanize } from '@erp/ui';
import { changedPropertiesText, contextChangeOf, contextComparison, diffLabelsOf, isContextChange, reasonOf, recordNameOf } from './activity-context';

/** A change of the working context as the Administration service writes it: the ids and the names of the whole old and the whole new context. */
const side = (company: [number, string], branch: [number, string] | null, period: [number, string] | null) => ({
  companyId: company[0],
  company: company[1],
  branchId: branch?.[0] ?? null,
  branch: branch?.[1] ?? null,
  financialYearId: 41,
  financialYear: 'FY2026',
  financialPeriodId: period?.[0] ?? null,
  financialPeriod: period?.[1] ?? null,
});

const context = (overrides: Record<string, unknown> = {}) => ({
  activityType: 'ChangeActiveBranch',
  oldValues: { companyId: 1, branchId: 11, financialPeriodId: 301 },
  newValues: { companyId: 1, branchId: 12, financialPeriodId: 301 },
  additionalMetadata: {
    label: "'Northwind Traders' / 'Dubai Marina' / 'November 2026'",
    labels: { record: "'Northwind Traders' / 'Dubai Marina' / 'November 2026'", company: 'Northwind Traders', branch: 'Dubai Marina', financialPeriod: 'November 2026' },
    old: side([1, 'Northwind Traders'], [11, 'Head office'], [301, 'November 2026']),
    new: side([1, 'Northwind Traders'], [12, 'Dubai Marina'], [301, 'November 2026']),
  } as Record<string, unknown> | null,
  ...overrides,
});

describe('a change of the working context', () => {
  it('is the three kinds of entry that are a person choosing where to work, and nothing else', () => {
    expect(['ChangeActiveCompany', 'ChangeActiveBranch', 'ChangeActiveFinancialPeriod'].every(isContextChange)).toBe(true);
    expect(['Update', 'ChangeUserRole', 'ChangeUserAccess', 'Login', 'ChangeStatus', 'ChangeActive'].some(isContextChange)).toBe(false);
  });

  it('is where the person was and where they are, by name, as the Administration service writes it', () => {
    expect(contextChangeOf(context())).toEqual({
      from: { company: 'Northwind Traders', branch: 'Head office', financialYear: 'FY2026', financialPeriod: 'November 2026' },
      to: { company: 'Northwind Traders', branch: 'Dubai Marina', financialYear: 'FY2026', financialPeriod: 'November 2026' },
    });
  });

  it('has no "from" for the first choice a person made (the old context is null), and says it', () => {
    const change = contextChangeOf(
      context({ oldValues: null, newValues: { companyId: 1, branchId: null, financialPeriodId: null }, additionalMetadata: { old: null, new: side([1, 'Northwind Traders'], null, null) } }),
    );

    expect(change?.from).toBeNull();
    expect(change?.to).toEqual({ company: 'Northwind Traders', branch: null, financialYear: 'FY2026', financialPeriod: null });
  });

  it('gives the id for a part that has one and no name, which is at least something to go by', () => {
    const change = contextChangeOf(
      context({ oldValues: null, newValues: null, additionalMetadata: { old: { companyId: 1, company: null, branchId: 11, branch: '  ' }, new: { companyId: 2, company: 'Contoso', branchId: 21, branch: null } } }),
    );

    expect(change?.from).toEqual({ company: '#1', branch: '#11', financialYear: null, financialPeriod: null });
    expect(change?.to).toEqual({ company: 'Contoso', branch: '#21', financialYear: null, financialPeriod: null });
  });

  it('goes to the ids in the values for a part the metadata says nothing of', () => {
    const change = contextChangeOf(context({ additionalMetadata: { new: { company: 'Northwind Traders' } } }));

    expect(change?.to).toEqual({ company: 'Northwind Traders', branch: '#12', financialYear: null, financialPeriod: '#301' });
    expect(change?.from).toEqual({ company: '#1', branch: '#11', financialYear: null, financialPeriod: '#301' });
  });

  it('believes a writer that says there is no branch, and does not go looking for one in the values', () => {
    const change = contextChangeOf(context({ additionalMetadata: { new: { company: 'Northwind Traders', branch: null, financialPeriod: 'May' } } }));

    expect(change?.to).toEqual({ company: 'Northwind Traders', branch: null, financialYear: null, financialPeriod: 'May' });
  });

  it('does not take a number for a name', () => {
    const change = contextChangeOf(context({ additionalMetadata: { new: { company: 5, companyId: 5 } } }));

    expect(change?.to.company).toBe('#5');
  });

  it('is nothing for an entry that is not a change of context, or that says nothing about where the person went', () => {
    expect(contextChangeOf(context({ activityType: 'Update' }))).toBeNull();
    expect(contextChangeOf(context({ oldValues: null, newValues: null, additionalMetadata: null }))).toBeNull();
    expect(contextChangeOf(context({ newValues: {}, additionalMetadata: { new: {} } }))).toBeNull();
    expect(contextChangeOf(context({ newValues: null, additionalMetadata: { old: side([1, 'A'], null, null), new: 'Contoso' } }))).toBeNull();
  });

  describe('as a comparison', () => {
    it('has a row of words for each part, from and to', () => {
      const change = contextChangeOf(context());
      const { from, to } = contextComparison(change!);

      expect(from).toEqual({ Company: 'Northwind Traders', Branch: 'Head office', 'Financial year': 'FY2026', 'Financial period': 'November 2026' });
      expect(to).toEqual({ Company: 'Northwind Traders', Branch: 'Dubai Marina', 'Financial year': 'FY2026', 'Financial period': 'November 2026' });
    });

    it('leaves out a part that neither side has, and keeps one that only a side has', () => {
      const change = contextChangeOf(context({ oldValues: null, newValues: null, additionalMetadata: { old: { company: 'A', branch: 'B' }, new: { company: 'C', financialPeriod: 'May' } } }));
      const { from, to } = contextComparison(change!);

      expect(Object.keys(to)).toEqual(['Company', 'Branch', 'Financial period']);
      expect(from).toEqual({ Company: 'A', Branch: 'B', 'Financial period': null });
      expect(to).toEqual({ Company: 'C', Branch: null, 'Financial period': 'May' });
    });

    it('has nothing to come from for the first choice', () => {
      const change = contextChangeOf(context({ oldValues: null, additionalMetadata: { new: { company: 'A' } } }));

      expect(contextComparison(change!).from).toBeNull();
    });
  });
});

describe('the name of a record', () => {
  it('is labels.record, which every entry has, and the label an entry was written with when it has no such thing', () => {
    expect(recordNameOf({ additionalMetadata: { label: 'Ada Lovelace', labels: { record: 'Ada L.' } } })).toBe('Ada L.');
    expect(recordNameOf({ additionalMetadata: { labels: { record: 'Northwind Traders' } } })).toBe('Northwind Traders');
    expect(recordNameOf({ additionalMetadata: { label: 'Ada Lovelace' } })).toBe('Ada Lovelace');
  });

  it('is nothing when the entry names none, or the name is blank or not a name', () => {
    expect(recordNameOf({ additionalMetadata: null })).toBeNull();
    expect(recordNameOf({ additionalMetadata: { label: '  ' } })).toBeNull();
    expect(recordNameOf({ additionalMetadata: { label: { nothing: 1 }, labels: { record: 7 } } })).toBeNull();
    expect(recordNameOf({ additionalMetadata: { labels: { name: 'Accountant' } } })).toBeNull();
  });
});

describe('the reason of an entry', () => {
  it('is the reason it says, if it says one', () => {
    expect(reasonOf({ additionalMetadata: { label: 'FY2026', reason: 'The auditors found a mistake.' } })).toBe('The auditors found a mistake.');
    expect(reasonOf({ additionalMetadata: { label: 'FY2026' } })).toBeNull();
    expect(reasonOf({ additionalMetadata: null })).toBeNull();
  });
});

describe('the words for the values of an entry', () => {
  const entry = (labels: unknown) => ({ additionalMetadata: { label: 'Ada', labels } });

  it('is nothing when the entry has no labels, or no words for values', () => {
    expect(diffLabelsOf({ additionalMetadata: null })).toBeUndefined();
    expect(diffLabelsOf(entry('Ada'))).toBeUndefined();
    expect(diffLabelsOf(entry({}))).toBeUndefined();
    expect(diffLabelsOf(entry({ record: 'Ada', company: 'Northwind', branch: 'HQ', financialPeriod: 'May' }))).toBeUndefined();
  });

  it('reads the words for each id of a property: the property, the id, and what it stood for', () => {
    expect(diffLabelsOf(entry({ record: 'Ada', values: { roleId: { '3': 'Viewer', '5': 'Accountant' } } }))).toEqual({ values: { roleId: { '3': 'Viewer', '5': 'Accountant' } } });
  });

  it('reads the words for several properties', () => {
    expect(diffLabelsOf(entry({ values: { roleId: { '3': 'Viewer' }, defaultBranchId: { '11': 'Head office' } } }))).toEqual({
      values: { roleId: { '3': 'Viewer' }, defaultBranchId: { '11': 'Head office' } },
    });
  });

  it('does not make up words: a blank one, one that is not text, or a property that is not a list of ids gets none', () => {
    expect(diffLabelsOf(entry({ values: { roleId: { '3': '', '4': null, '5': 7 } } }))).toBeUndefined();
    expect(diffLabelsOf(entry({ values: { roleId: 'Viewer', other: ['Viewer'] } }))).toBeUndefined();
    expect(diffLabelsOf(entry({ values: 'roleId' }))).toBeUndefined();
  });

  it('does not take the names of the company, the branch or the period, which say where the entry is, for words for the values', () => {
    expect(diffLabelsOf(entry({ company: 'Northwind', branch: 'HQ', financialPeriod: 'May', roleId: { '3': 'Viewer' } }))).toBeUndefined();
  });
});

describe('the sentence under an entry of a history', () => {
  it('lists the names of the properties it changed, made readable', () => {
    expect(changedPropertiesText(['displayName', 'email'], humanize)).toBe('Changed: Display name, Email.');
  });

  it('is nothing for an entry that changed none that it names', () => {
    expect(changedPropertiesText([], humanize)).toBe('');
    expect(changedPropertiesText(null, humanize)).toBe('');
    expect(changedPropertiesText([''], humanize)).toBe('');
  });
});
