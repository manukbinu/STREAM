import type { AccessCompany, SaveUserAccess, UserAccess } from './user-models';

/** One company in the access form: whether the person has it, and which of its branches. */
export interface AccessCompanyValue {
  readonly companyId: number;
  readonly assigned: boolean;
  /** Every branch of the company, including ones added later. */
  readonly allBranches: boolean;
  /** The branches, when it is not all of them. */
  readonly branchIds: readonly number[];
}

/** What the access tab edits. */
export interface AccessValue {
  readonly roleIds: readonly number[];
  readonly companies: readonly AccessCompanyValue[];
  readonly defaultCompanyId: number | null;
  readonly defaultBranchId: number | null;
}

/** The form's value for what the server says a person has. */
export function toAccessValue(access: UserAccess): AccessValue {
  return {
    roleIds: access.roles.filter((role) => role.assigned).map((role) => role.id),
    companies: access.companies.map((company) => ({
      companyId: company.id,
      assigned: company.assigned,
      allBranches: company.assigned && company.allBranches,
      branchIds: company.branches.filter((branch) => branch.assigned).map((branch) => branch.id),
    })),
    defaultCompanyId: access.defaultCompanyId,
    defaultBranchId: access.defaultBranchId,
  };
}

/**
 * What to send to save it. Whatever the person using the screen may not manage (a role that grants more than they hold, a company outside
 * their own scope) is sent exactly as it is: the server refuses a request that adds or removes one, and keeps it when it is left alone.
 */
export function toSaveAccess(access: UserAccess, value: AccessValue): SaveUserAccess {
  const roleIds = access.roles.filter((role) => (role.assignable ? value.roleIds.includes(role.id) : role.assigned)).map((role) => role.id);

  const companies = access.companies.flatMap((company) => {
    const chosen = value.companies.find((candidate) => candidate.companyId === company.id);
    if (!company.assignable) {
      return company.assigned
        ? [{ companyId: company.id, allBranches: company.allBranches, branchIds: company.allBranches ? [] : company.branches.filter((branch) => branch.assigned).map((branch) => branch.id) }]
        : [];
    }
    if (chosen === undefined || !chosen.assigned) {
      return [];
    }
    return [{ companyId: company.id, allBranches: chosen.allBranches, branchIds: chosen.allBranches ? [] : [...chosen.branchIds] }];
  });

  // A default is kept only while it still points at something the person has.
  const defaultCompany = companies.find((company) => company.companyId === value.defaultCompanyId);
  const defaultBranchId =
    defaultCompany === undefined || value.defaultBranchId === null
      ? null
      : (defaultCompany.allBranches ? access.companies.find((company) => company.id === defaultCompany.companyId)?.branches.some((branch) => branch.id === value.defaultBranchId) : defaultCompany.branchIds.includes(value.defaultBranchId))
        ? value.defaultBranchId
        : null;

  return { version: access.version, roleIds, companies, defaultCompanyId: defaultCompany?.companyId ?? null, defaultBranchId };
}

/** The companies of the form that are in the way of saving: assigned, but not all branches and none chosen. */
export function companiesWithoutBranches(access: UserAccess, value: AccessValue): readonly AccessCompany[] {
  return access.companies.filter((company) => {
    const chosen = value.companies.find((candidate) => candidate.companyId === company.id);
    return company.assignable && chosen?.assigned === true && !chosen.allBranches && chosen.branchIds.length === 0;
  });
}

/** Whether the person's access differs from what the server has. */
export function isAccessChanged(access: UserAccess, value: AccessValue): boolean {
  const before = toAccessValue(access);
  const sameIds = (a: readonly number[], b: readonly number[]) => a.length === b.length && [...a].sort((x, y) => x - y).every((id, index) => id === [...b].sort((x, y) => x - y)[index]);

  return (
    !sameIds(before.roleIds, value.roleIds) ||
    before.defaultCompanyId !== value.defaultCompanyId ||
    before.defaultBranchId !== value.defaultBranchId ||
    before.companies.some((company) => {
      const now = value.companies.find((candidate) => candidate.companyId === company.companyId);
      return now === undefined || now.assigned !== company.assigned || now.allBranches !== company.allBranches || !sameIds(company.branchIds, now.branchIds);
    })
  );
}
