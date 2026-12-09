export interface RoleSummary {
  readonly id: number;
  readonly code: string;
  readonly name: string;
  readonly description: string | null;
  readonly isActive: boolean;
  /** A role the platform itself relies on: it cannot be changed, switched off or deleted. */
  readonly isSystem: boolean;
  readonly isDeleted: boolean;
  /** How many people hold it. */
  readonly userCount: number;
  readonly version: number;
}

export interface RoleDetail extends RoleSummary {
  readonly createdAt: string;
  readonly modifiedAt: string | null;
}

export interface CreateRole {
  readonly code: string;
  readonly name: string;
  readonly description: string | null;
}

export interface UpdateRole {
  readonly name: string;
  readonly description: string | null;
}
