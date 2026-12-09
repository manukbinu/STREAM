export interface RoleRef {
  readonly id: number;
  readonly name: string;
}

export interface UserSummary {
  readonly id: number;
  readonly username: string;
  readonly displayName: string;
  readonly email: string | null;
  readonly isActive: boolean;
  readonly isDeleted: boolean;
  readonly isLockedOut: boolean;
  readonly mustChangePassword: boolean;
  readonly lastLoginAt: string | null;
  readonly roles: readonly RoleRef[];
  readonly version: number;
}

export interface UserDetail extends UserSummary {
  /** The person may use every company, present and future (the first administrator). It is not something a screen can give. */
  readonly hasAllCompaniesAccess: boolean;
  readonly createdAt: string;
  readonly modifiedAt: string | null;
}

export interface CreateUser {
  readonly username: string;
  readonly displayName: string;
  readonly email: string | null;
  readonly password: string;
}

export interface UpdateUser {
  readonly displayName: string;
  readonly email: string | null;
}

/** One role as the access form offers it. */
export interface AccessRole {
  readonly id: number;
  readonly code: string;
  readonly name: string;
  readonly isSystem: boolean;
  readonly isActive: boolean;
  readonly assigned: boolean;
  /** The person using this screen may give or take this role (they hold every permission it grants). */
  readonly assignable: boolean;
}

export interface AccessBranch {
  readonly id: number;
  readonly code: string;
  readonly name: string;
  readonly isActive: boolean;
  readonly assigned: boolean;
}

/** One company as the access form offers it, with the person's current access to it. */
export interface AccessCompany {
  readonly id: number;
  readonly code: string;
  readonly name: string;
  readonly isActive: boolean;
  readonly assigned: boolean;
  readonly allBranches: boolean;
  /** Within the scope of the person using this screen, so they may change it. */
  readonly assignable: boolean;
  readonly branches: readonly AccessBranch[];
}

/** `GET /api/v1/administration/users/{id}/access`: what the person has, and what the person using the screen may offer. */
export interface UserAccess {
  readonly version: number;
  readonly hasAllCompanies: boolean;
  readonly roles: readonly AccessRole[];
  readonly companies: readonly AccessCompany[];
  readonly defaultCompanyId: number | null;
  readonly defaultBranchId: number | null;
}

export interface SaveUserAccess {
  readonly version: number;
  readonly roleIds: readonly number[];
  readonly companies: readonly { readonly companyId: number; readonly allBranches: boolean; readonly branchIds: readonly number[] }[];
  readonly defaultCompanyId: number | null;
  readonly defaultBranchId: number | null;
}
