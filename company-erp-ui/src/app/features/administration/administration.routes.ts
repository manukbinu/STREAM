import { Routes } from '@angular/router';
import { permissionGuard } from '@erp/core';
import { ADMINISTRATION_PERMISSIONS as permissions } from './permissions';

/**
 * The Administration screens, loaded together and only when one of them is opened. Each is a list; adding, changing and looking at a record
 * happen in the modal over it, so there is no route to add or edit (docs/adr/0015, 0028). The menu entries that have no screen yet (the activity
 * log) are not here: they land on the placeholder like every other entry.
 */
export const ADMINISTRATION_ROUTES: Routes = [
  {
    path: 'companies',
    title: 'Companies',
    canActivate: [permissionGuard(permissions.company.view)],
    loadComponent: () => import('./companies/company-list').then((module) => module.CompanyList),
  },
  {
    path: 'branches',
    title: 'Branches',
    canActivate: [permissionGuard(permissions.branch.view)],
    loadComponent: () => import('./branches/branch-list').then((module) => module.BranchList),
  },
  {
    path: 'users',
    title: 'Users',
    canActivate: [permissionGuard(permissions.user.view)],
    loadComponent: () => import('./users/user-list').then((module) => module.UserList),
  },
  {
    path: 'roles',
    title: 'Roles',
    canActivate: [permissionGuard(permissions.role.view)],
    loadComponent: () => import('./roles/role-list').then((module) => module.RoleList),
  },
  // Financial Management (Stage 5B, docs/adr/0017): a year and its periods. A screen that needs a period in the working context asks for one
  // itself; nothing is gated on it yet, because no business screen exists.
  {
    path: 'financial-years',
    title: 'Financial years',
    canActivate: [permissionGuard(permissions.financialYear.view)],
    loadComponent: () => import('./financial/financial-years/financial-year-list').then((module) => module.FinancialYearList),
  },
  {
    path: 'financial-periods',
    title: 'Financial periods',
    canActivate: [permissionGuard(permissions.financialPeriod.view)],
    loadComponent: () => import('./financial/financial-periods/financial-period-list').then((module) => module.FinancialPeriodList),
  },
];
