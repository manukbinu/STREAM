import { Routes } from '@angular/router';
import { permissionGuard } from '@erp/core';
import { PROCUREMENT_PERMISSIONS as permissions } from './permissions';

/**
 * The Procurement screens, loaded together and only when one of them is opened. Each list opens its records in the modal over it
 * (docs/adr/0015, 0028). A menu entry that has no screen yet (Activity, Report and Settings are still to be defined) is not here: it lands
 * on the placeholder like every other entry.
 */
export const PROCUREMENT_ROUTES: Routes = [
  {
    path: 'items',
    title: 'Items',
    canActivate: [permissionGuard(permissions.item.view)],
    loadComponent: () => import('./items/item-list').then((module) => module.ItemList),
  },
  {
    path: 'product-groups',
    title: 'Item groups',
    canActivate: [permissionGuard(permissions.productGroup.view)],
    loadComponent: () => import('./product-groups/product-group-list').then((module) => module.ProductGroupList),
  },
  {
    path: 'units-of-measure',
    title: 'Units of measure',
    canActivate: [permissionGuard(permissions.unitOfMeasure.view)],
    loadComponent: () => import('./units-of-measure/unit-of-measure-list').then((module) => module.UnitOfMeasureList),
  },
  {
    path: 'product-certificates',
    title: 'Product certificates',
    canActivate: [permissionGuard(permissions.productCertificate.view)],
    loadComponent: () => import('./product-certificates/product-certificate-list').then((module) => module.ProductCertificateList),
  },
];
