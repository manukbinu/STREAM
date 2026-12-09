/**
 * The permission codes of the Administration screens, as the server writes them (CompanyERP/BuildingBlocks/Contracts/Authorization). The
 * screens use them to show or hide what the person may do; the server refuses what they may not, whatever the screen shows.
 */
const records = (page: string) => ({
  view: `${page}.view`,
  create: `${page}.create`,
  edit: `${page}.edit`,
  delete: `${page}.delete`,
  restore: `${page}.restore`,
});

export const ADMINISTRATION_PERMISSIONS = {
  company: records('administration.basic.companies.company'),
  branch: records('administration.basic.branches.branch'),
  user: records('administration.basic.users.user'),
  /** A person's roles, companies and branches: a permission of its own, apart from editing the person. */
  userAccess: { view: 'administration.basic.users.access.view', edit: 'administration.basic.users.access.edit' },
  role: records('administration.basic.roles.role'),
} as const;
