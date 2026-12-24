import { inject } from '@angular/core';
import { Routes } from '@angular/router';
import { MAIL_ACCOUNT_PAGE, permissionGuard } from '@erp/core';
import { leaveMailConfigurationGuard } from './mail-configuration/leave-mail-configuration.guard';
import { OPERATIONS_PERMISSIONS as permissions } from './permissions';
import { leaveRfqSettingsGuard } from './rfq-settings/leave-rfq-settings.guard';

/**
 * The Operations screens, loaded together and only when one of them is opened. Each list opens its records in the modal over it
 * (docs/adr/0015, 0028). A menu entry that has no screen yet is not here: it lands on the placeholder like every other entry.
 */
export const OPERATIONS_ROUTES: Routes = [
  {
    path: 'rfqs',
    title: 'RFQs',
    canActivate: [permissionGuard(permissions.rfq.view)],
    loadComponent: () => import('./rfqs/rfq-list').then((module) => module.RfqList),
  },
  {
    path: 'supplier-quotations',
    title: 'Supplier quotations',
    canActivate: [permissionGuard(permissions.supplierQuotation.view)],
    loadComponent: () => import('./supplier-quotations/quotation-list').then((module) => module.QuotationList),
  },
  {
    path: 'price-comparisons',
    title: 'Price comparisons',
    canActivate: [permissionGuard(permissions.priceComparison.view)],
    loadComponent: () => import('./price-comparisons/comparison-list').then((module) => module.ComparisonList),
  },
  {
    path: 'cost-sheets',
    title: 'Cost sheets',
    canActivate: [permissionGuard(permissions.costSheet.view)],
    loadComponent: () => import('./cost-sheets/cost-sheet-list').then((module) => module.CostSheetList),
  },
  {
    path: 'proposals',
    title: 'Proposals',
    canActivate: [permissionGuard(permissions.proposal.view)],
    loadComponent: () => import('./proposals/proposal-list').then((module) => module.ProposalList),
  },
  {
    path: 'customers',
    title: 'Customers',
    canActivate: [permissionGuard(permissions.customer.view)],
    loadComponent: () => import('./customers/customer-list').then((module) => module.CustomerList),
  },
  {
    path: 'suppliers',
    title: 'Suppliers',
    canActivate: [permissionGuard(permissions.supplier.view)],
    loadComponent: () => import('./suppliers/supplier-list').then((module) => module.SupplierList),
  },
  {
    path: 'payment-schedules',
    title: 'Payment schedules',
    canActivate: [permissionGuard(permissions.paymentSchedule.view)],
    loadComponent: () => import('./payment-schedules/payment-schedule-list').then((module) => module.PaymentScheduleList),
  },
  {
    path: 'terms-and-conditions',
    title: 'Terms and conditions',
    canActivate: [permissionGuard(permissions.terms.view)],
    loadComponent: () => import('./terms-and-conditions/terms-list').then((module) => module.TermsList),
  },
  {
    path: 'document-types',
    title: 'Document types',
    canActivate: [permissionGuard(permissions.documentType.view)],
    loadComponent: () => import('./document-types/document-type-list').then((module) => module.DocumentTypeList),
  },
  {
    path: 'supplier-categories',
    title: 'Supplier categories',
    canActivate: [permissionGuard(permissions.supplierCategory.view)],
    loadComponent: () => import('./supplier-categories/supplier-category-list').then((module) => module.SupplierCategoryList),
  },
  {
    path: 'rfq-types',
    title: 'RFQ types',
    canActivate: [permissionGuard(permissions.rfqType.view)],
    loadComponent: () => import('./rfq-types/rfq-type-list').then((module) => module.RfqTypeList),
  },
  {
    path: 'charge-types',
    title: 'Charge types',
    canActivate: [permissionGuard(permissions.chargeType.view)],
    loadComponent: () => import('./charge-types/charge-type-list').then((module) => module.ChargeTypeList),
  },
  {
    path: 'branch-settings',
    title: 'Branch-wise settings',
    canActivate: [permissionGuard(permissions.branchSettings.view)],
    loadComponent: () => import('./branch-settings/branch-settings-page').then((module) => module.BranchSettingsPage),
  },
  {
    path: 'rfq-settings',
    title: 'RFQ settings',
    canActivate: [permissionGuard(permissions.rfqSettings.view)],
    canDeactivate: [leaveRfqSettingsGuard],
    loadComponent: () => import('./rfq-settings/rfq-settings-page').then((module) => module.RfqSettingsPage),
  },
  {
    // Each person's own mail (docs/adr/0054). The page is Settings': Operations may not import it, so the application's root hands it over (it is the same page as Settings, Mail).
    path: 'mail-configuration',
    title: 'Mail configuration',
    canActivate: [permissionGuard(permissions.mailConfiguration.view)],
    canDeactivate: [leaveMailConfigurationGuard],
    loadComponent: () => inject(MAIL_ACCOUNT_PAGE)(),
  },
];
