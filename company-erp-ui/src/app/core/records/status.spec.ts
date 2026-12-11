import { STATUS_FILTER_VALUES, recordStatus } from './status';

describe('record status', () => {
  it('says active, inactive and deleted in words, with a tone', () => {
    expect(recordStatus({ isActive: true, isDeleted: false })).toEqual({ label: 'Active', tone: 'success' });
    expect(recordStatus({ isActive: false, isDeleted: false })).toEqual({ label: 'Inactive', tone: 'warning' });
    expect(recordStatus({ isActive: true, isDeleted: true })).toEqual({ label: 'Deleted', tone: 'neutral' });
  });

  it('filters by the values the API understands', () => {
    expect(STATUS_FILTER_VALUES).toEqual(['all', 'active', 'inactive', 'deleted']);
  });
});
