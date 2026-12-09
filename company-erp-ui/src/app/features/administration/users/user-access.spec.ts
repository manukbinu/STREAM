import { companiesWithoutBranches, isAccessChanged, toAccessValue, toSaveAccess } from './user-access';
import type { UserAccess } from './user-models';

const ACCESS: UserAccess = {
  version: 7,
  hasAllCompanies: false,
  roles: [
    { id: 1, code: 'accountant', name: 'Accountant', isSystem: false, isActive: true, assigned: true, assignable: true },
    { id: 2, code: 'buyer', name: 'Buyer', isSystem: false, isActive: true, assigned: false, assignable: true },
    { id: 3, code: 'system-administrator', name: 'System Administrator', isSystem: true, isActive: true, assigned: true, assignable: false },
    { id: 4, code: 'auditor', name: 'Auditor', isSystem: false, isActive: true, assigned: false, assignable: false },
  ],
  companies: [
    {
      id: 10,
      code: 'NWT',
      name: 'Northwind',
      isActive: true,
      assigned: true,
      allBranches: false,
      assignable: true,
      branches: [
        { id: 101, code: 'HQ', name: 'Head office', isActive: true, assigned: true },
        { id: 102, code: 'LOS', name: 'Lagos', isActive: true, assigned: false },
      ],
    },
    { id: 20, code: 'CON', name: 'Contoso', isActive: true, assigned: false, allBranches: false, assignable: true, branches: [{ id: 201, code: 'CMB', name: 'Cambridge', isActive: true, assigned: false }] },
    { id: 30, code: 'FAB', name: 'Fabrikam', isActive: true, assigned: true, allBranches: true, assignable: false, branches: [{ id: 301, code: 'BER', name: 'Berlin', isActive: true, assigned: true }] },
  ],
  defaultCompanyId: 10,
  defaultBranchId: 101,
};

describe('a person\'s access, as a form', () => {
  it('reads what the server says: roles held, companies and the branches of each, the defaults', () => {
    expect(toAccessValue(ACCESS)).toEqual({
      roleIds: [1, 3],
      companies: [
        { companyId: 10, assigned: true, allBranches: false, branchIds: [101] },
        { companyId: 20, assigned: false, allBranches: false, branchIds: [] },
        { companyId: 30, assigned: true, allBranches: true, branchIds: [301] },
      ],
      defaultCompanyId: 10,
      defaultBranchId: 101,
    });
  });

  it('saves nothing new when nothing was touched, and says so', () => {
    const value = toAccessValue(ACCESS);

    expect(isAccessChanged(ACCESS, value)).toBe(false);
    expect(toSaveAccess(ACCESS, value)).toEqual({
      version: 7,
      roleIds: [1, 3],
      companies: [
        { companyId: 10, allBranches: false, branchIds: [101] },
        { companyId: 30, allBranches: true, branchIds: [] },
      ],
      defaultCompanyId: 10,
      defaultBranchId: 101,
    });
  });

  it('adds and removes roles the person using the screen may manage', () => {
    const value = { ...toAccessValue(ACCESS), roleIds: [2, 3] };

    expect(isAccessChanged(ACCESS, value)).toBe(true);
    expect(toSaveAccess(ACCESS, value).roleIds).toEqual([2, 3]);
  });

  it('sends a role the person using the screen may not manage exactly as it is, whatever the form says', () => {
    // The form has lost the system role and gained the auditor: neither may be touched by this person.
    const value = { ...toAccessValue(ACCESS), roleIds: [1, 4] };

    expect(toSaveAccess(ACCESS, value).roleIds).toEqual([1, 3]);
  });

  it('adds a company with all its branches or with a list, and drops one that was unticked', () => {
    const value = {
      ...toAccessValue(ACCESS),
      companies: [
        { companyId: 10, assigned: false, allBranches: false, branchIds: [] },
        { companyId: 20, assigned: true, allBranches: false, branchIds: [201] },
        { companyId: 30, assigned: true, allBranches: true, branchIds: [301] },
      ],
    };

    const saved = toSaveAccess(ACCESS, value);

    expect(saved.companies).toEqual([
      { companyId: 20, allBranches: false, branchIds: [201] },
      { companyId: 30, allBranches: true, branchIds: [] },
    ]);
    // The default company was dropped, so the defaults go with it.
    expect(saved.defaultCompanyId).toBeNull();
    expect(saved.defaultBranchId).toBeNull();
  });

  it('ignores the branch list of a company that has all branches', () => {
    const value = { ...toAccessValue(ACCESS), companies: toAccessValue(ACCESS).companies.map((company) => (company.companyId === 10 ? { ...company, allBranches: true } : company)) };

    expect(toSaveAccess(ACCESS, value).companies[0]).toEqual({ companyId: 10, allBranches: true, branchIds: [] });
  });

  it('keeps a company outside the scope of the person using the screen as it is, even if the form lost it', () => {
    const value = { ...toAccessValue(ACCESS), companies: toAccessValue(ACCESS).companies.filter((company) => company.companyId !== 30) };

    expect(toSaveAccess(ACCESS, value).companies.map((company) => company.companyId)).toEqual([10, 30]);
  });

  it('keeps a default branch only while it belongs to the default company\'s choice', () => {
    const base = toAccessValue(ACCESS);

    // The branch is no longer one of the chosen ones.
    const dropped = { ...base, companies: base.companies.map((company) => (company.companyId === 10 ? { ...company, branchIds: [102] } : company)) };
    expect(toSaveAccess(ACCESS, dropped).defaultBranchId).toBeNull();
    expect(toSaveAccess(ACCESS, dropped).defaultCompanyId).toBe(10);

    // With all branches any branch of the company will do.
    const all = { ...base, companies: base.companies.map((company) => (company.companyId === 10 ? { ...company, allBranches: true } : company)), defaultBranchId: 102 };
    expect(toSaveAccess(ACCESS, all).defaultBranchId).toBe(102);
  });

  it('notices a company that is ticked with neither all branches nor any branch', () => {
    const value = { ...toAccessValue(ACCESS), companies: [{ companyId: 10, assigned: true, allBranches: false, branchIds: [] }, ...toAccessValue(ACCESS).companies.slice(1)] };

    expect(companiesWithoutBranches(ACCESS, value).map((company) => company.id)).toEqual([10]);
    expect(companiesWithoutBranches(ACCESS, toAccessValue(ACCESS))).toEqual([]);
  });

  it('knows a change of default, of a branch or of a company even when the roles are the same', () => {
    const base = toAccessValue(ACCESS);

    expect(isAccessChanged(ACCESS, { ...base, defaultCompanyId: null })).toBe(true);
    expect(isAccessChanged(ACCESS, { ...base, companies: base.companies.map((company) => (company.companyId === 10 ? { ...company, branchIds: [101, 102] } : company)) })).toBe(true);
    expect(isAccessChanged(ACCESS, { ...base, roleIds: [3, 1] })).toBe(false);
  });
});
