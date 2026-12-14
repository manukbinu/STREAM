import { TestBed } from '@angular/core/testing';
import { Router, provideRouter, type ActivatedRouteSnapshot, type CanActivateFn, type RouterStateSnapshot } from '@angular/router';
import { PermissionStore } from '@erp/core';
import { ItemCategoryList } from './item-categories/item-category-list';
import { ItemList } from './items/item-list';
import { ManufacturerList } from './manufacturers/manufacturer-list';
import { PROCUREMENT_PERMISSIONS } from './permissions';
import { PROCUREMENT_ROUTES } from './procurement.routes';
import { ProductGroupList } from './product-groups/product-group-list';
import { UnitOfMeasureList } from './units-of-measure/unit-of-measure-list';

describe('the Procurement routes', () => {
  const routeOf = (path: string) => PROCUREMENT_ROUTES.find((candidate) => candidate.path === path);

  describe.each([
    ['items', 'Items', PROCUREMENT_PERMISSIONS.item.view, () => ItemList],
    ['item-categories', 'Item categories', PROCUREMENT_PERMISSIONS.itemCategory.view, () => ItemCategoryList],
    ['manufacturers', 'Manufacturers', PROCUREMENT_PERMISSIONS.manufacturer.view, () => ManufacturerList],
    ['product-groups', 'Product groups', PROCUREMENT_PERMISSIONS.productGroup.view, () => ProductGroupList],
    ['units-of-measure', 'Units of measure', PROCUREMENT_PERMISSIONS.unitOfMeasure.view, () => UnitOfMeasureList],
  ] as const)('%s', (path, title, view, screen) => {
    it('is a screen of its own, with a title, loaded when it is opened', async () => {
      const route = routeOf(path);

      expect(route?.title).toBe(title);
      expect(typeof route?.loadComponent).toBe('function');
      expect(await (route?.loadComponent as () => Promise<unknown>)()).toBe(screen());
    });

    it(`asks for ${view}, and for nothing else`, async () => {
      const asked: string[][] = [];
      TestBed.configureTestingModule({
        providers: [
          provideRouter([]),
          {
            provide: PermissionStore,
            useValue: {
              ensureLoaded: () => Promise.resolve(),
              canAny: (codes: readonly string[]) => {
                asked.push([...codes]);
                return codes.includes(view);
              },
            },
          },
        ],
      });
      const guards = routeOf(path)?.canActivate as CanActivateFn[];

      expect(guards).toHaveLength(1);
      const answer = await TestBed.runInInjectionContext(() => guards[0]({} as ActivatedRouteSnapshot, {} as RouterStateSnapshot));

      expect(asked).toEqual([[view]]);
      expect(answer).toBe(true);
    });

    it('sends a person who may not see it to the page that says so', async () => {
      TestBed.configureTestingModule({
        providers: [provideRouter([]), { provide: PermissionStore, useValue: { ensureLoaded: () => Promise.resolve(), canAny: () => false } }],
      });
      const guards = routeOf(path)?.canActivate as CanActivateFn[];

      const answer = await TestBed.runInInjectionContext(() => guards[0]({} as ActivatedRouteSnapshot, {} as RouterStateSnapshot));

      expect(TestBed.inject(Router).serializeUrl(answer as ReturnType<Router['parseUrl']>)).toBe('/forbidden');
    });
  });

  it('has no route to add or change a record: those open in the modal over the list', () => {
    const paths = PROCUREMENT_ROUTES.map((route) => route.path ?? '');

    expect(paths.filter((path) => /(^|\/)(new|create|add|edit)$/.test(path))).toEqual([]);
    expect(paths).toEqual(['items', 'item-categories', 'manufacturers', 'product-groups', 'units-of-measure']);
  });

  it('says the permissions as the server writes them: every page of the basic section has its own', () => {
    expect(PROCUREMENT_PERMISSIONS.item).toEqual({
      view: 'procurement.basic.items.item.view',
      create: 'procurement.basic.items.item.create',
      edit: 'procurement.basic.items.item.edit',
      delete: 'procurement.basic.items.item.delete',
      restore: 'procurement.basic.items.item.restore',
      print: 'procurement.basic.items.item.print',
      export: 'procurement.basic.items.item.export',
    });
    expect(PROCUREMENT_PERMISSIONS.itemCategory.export).toBe('procurement.basic.item-categories.item-category.export');
    expect(PROCUREMENT_PERMISSIONS.manufacturer.print).toBe('procurement.basic.manufacturers.manufacturer.print');
    expect(PROCUREMENT_PERMISSIONS.productGroup).toEqual({
      view: 'procurement.basic.product-groups.product-group.view',
      create: 'procurement.basic.product-groups.product-group.create',
      edit: 'procurement.basic.product-groups.product-group.edit',
      delete: 'procurement.basic.product-groups.product-group.delete',
      restore: 'procurement.basic.product-groups.product-group.restore',
      print: 'procurement.basic.product-groups.product-group.print',
      export: 'procurement.basic.product-groups.product-group.export',
    });
    expect(PROCUREMENT_PERMISSIONS.unitOfMeasure.export).toBe('procurement.basic.units-of-measure.unit-of-measure.export');
    expect(PROCUREMENT_PERMISSIONS.itemCategory.view).toBe('procurement.basic.item-categories.item-category.view');
    expect(PROCUREMENT_PERMISSIONS.manufacturer.edit).toBe('procurement.basic.manufacturers.manufacturer.edit');
    expect(PROCUREMENT_PERMISSIONS.unitOfMeasure.restore).toBe('procurement.basic.units-of-measure.unit-of-measure.restore');
  });
});
