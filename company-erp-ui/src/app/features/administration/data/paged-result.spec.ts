import { toHttpParams } from './paged-result';

describe('toHttpParams', () => {
  it('writes what is set and leaves out what is not, so the API\'s own defaults apply', () => {
    const params = toHttpParams({ page: 2, pageSize: 25, sortBy: 'name', search: '', status: undefined, flag: false, other: null });

    expect(params.keys().sort()).toEqual(['flag', 'page', 'pageSize', 'sortBy']);
    expect(params.get('page')).toBe('2');
    expect(params.get('flag')).toBe('false');
  });
});
