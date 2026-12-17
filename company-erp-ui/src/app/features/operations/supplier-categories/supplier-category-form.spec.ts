import { HttpErrorResponse } from '@angular/common/http';
import { TestBed } from '@angular/core/testing';
import { ModalService, PERMISSION_CHECKER, type RecordModalData } from '@erp/ui';
import { lastValueFrom, of, throwError } from 'rxjs';
import { afterEach, beforeEach, vi } from 'vitest';
import { expectNoAxeViolations } from '../../../../testing/axe';
import { buttonByName, fieldByLabel, textOf, typeInto } from '../../../../testing/dom';
import { SupplierCategoryForm } from './supplier-category-form';
import type { SupplierCategory } from './supplier-category-models';
import { SupplierCategoriesApi } from './supplier-categories-api';

const STOCKIST: SupplierCategory = { id: 5, code: 'STOCKIST', name: 'Stockist', remarks: 'Sells from stock.', isActive: true, isDeleted: false, version: 3 };
const MANUFACTURER: SupplierCategory = { id: 9, code: 'MANUFACTURER', name: 'Manufacturer', remarks: null, isActive: true, isDeleted: false, version: 2 };

const refusal = (status: number, error: unknown) => throwError(() => new HttpErrorResponse({ status, error }));

describe('SupplierCategoryForm', () => {
  const create = vi.fn();
  const update = vi.fn();

  beforeEach(() => {
    create.mockReset();
    update.mockReset();
    TestBed.configureTestingModule({
      providers: [
        { provide: SupplierCategoriesApi, useValue: { create, update } },
        { provide: PERMISSION_CHECKER, useValue: { can: () => true } },
      ],
    });
  });

  afterEach(() => TestBed.inject(ModalService).closeAll());

  const dialog = () => document.querySelector('[role="dialog"]') as HTMLElement;
  const field = (label: string) => fieldByLabel(dialog(), label);
  const toggle = () => dialog().querySelector<HTMLInputElement>('input[role="switch"]') as HTMLInputElement;
  const NOTE = 'The code of the Manufacturer category cannot be changed: it is what makes a supplier a manufacturer.';

  async function open(mode: 'create' | 'edit' | 'view', record: SupplierCategory | null = null) {
    const ref = TestBed.inject(ModalService).open<SupplierCategoryForm, SupplierCategory, RecordModalData<SupplierCategory>>(SupplierCategoryForm, {
      title: 'Supplier category',
      mode,
      data: { id: record?.id ?? null, record },
    });
    await vi.waitFor(() => expect(dialog().querySelector('form')).not.toBeNull());
    return ref;
  }

  it('adds a category from its code, name and remarks, trimmed, active', async () => {
    create.mockReturnValue(of(STOCKIST));
    const ref = await open('create');

    typeInto(field('Code'), ' AGENT ');
    typeInto(field('Name'), ' Agent ');
    typeInto(field('Remarks'), '  Sells for others.  ');
    buttonByName(dialog(), 'Save').click();
    await lastValueFrom(ref.closed);

    expect(create).toHaveBeenCalledWith({ code: 'AGENT', name: 'Agent', remarks: 'Sells for others.', isActive: true });
  });

  it('asks for a code and a name', async () => {
    await open('create');

    buttonByName(dialog(), 'Save').click();

    await vi.waitFor(() => expect(textOf(dialog())).toContain('Code is required.'));
    expect(textOf(dialog())).toContain('Name is required.');
    expect(create).not.toHaveBeenCalled();
  });

  describe('an ordinary category', () => {
    it('has a code that can be changed, and is sent with the version it was read with', async () => {
      update.mockReturnValue(of(STOCKIST));
      const ref = await open('edit', STOCKIST);

      expect(field('Code').value).toBe('STOCKIST');
      expect(textOf(dialog())).not.toContain(NOTE);
      typeInto(field('Code'), 'STOCK');
      buttonByName(dialog(), 'Save').click();
      await lastValueFrom(ref.closed);

      expect(update).toHaveBeenCalledWith(5, { code: 'STOCK', name: 'Stockist', remarks: 'Sells from stock.', isActive: true, version: 3 });
    });

    it('can be switched off', async () => {
      await open('edit', STOCKIST);

      expect(toggle().disabled).toBe(false);
    });

    it('puts a taken code beside its box', async () => {
      update.mockReturnValue(refusal(409, { code: 'supplier_category.code_taken', detail: 'Another supplier category already has this code.' }));
      await open('edit', STOCKIST);

      buttonByName(dialog(), 'Save').click();

      await vi.waitFor(() => expect(textOf(dialog())).toContain('Another supplier category already has this code.'));
      expect(field('Code').getAttribute('aria-invalid')).toBe('true');
    });

    it('puts a refusal to change the code beside its box too, whether the server says it by field or only by code', async () => {
      update.mockReturnValue(refusal(409, { code: 'supplier_category.code_locked', detail: 'The code of the Manufacturer category cannot be changed.' }));
      await open('edit', STOCKIST);

      buttonByName(dialog(), 'Save').click();

      await vi.waitFor(() => expect(field('Code').getAttribute('aria-invalid')).toBe('true'));
      expect(textOf(dialog())).toContain('The code of the Manufacturer category cannot be changed.');
    });
  });

  describe('the Manufacturer category, which makes a supplier a manufacturer', () => {
    it('shows its code and does not let it be typed, and says why', async () => {
      await open('edit', MANUFACTURER);

      expect(() => field('Code')).toThrow();
      expect(textOf(dialog())).toContain('MANUFACTURER');
      expect(textOf(dialog())).toContain(NOTE);
    });

    it('stays active: its Status cannot be changed', async () => {
      await open('edit', MANUFACTURER);

      expect(toggle().checked).toBe(true);
      expect(toggle().disabled).toBe(true);
    });

    it('lets its name and remarks be changed, and sends its code as it is, with it staying active', async () => {
      update.mockReturnValue(of(MANUFACTURER));
      const ref = await open('edit', MANUFACTURER);

      typeInto(field('Name'), 'Makers');
      buttonByName(dialog(), 'Save').click();
      await lastValueFrom(ref.closed);

      expect(update).toHaveBeenCalledWith(9, { code: 'MANUFACTURER', name: 'Makers', remarks: null, isActive: true, version: 2 });
    });

    it('is known by its code, whatever the case and the spaces round it', async () => {
      await open('edit', { ...MANUFACTURER, code: ' manufacturer ' });

      expect(() => field('Code')).toThrow();
      expect(textOf(dialog())).toContain(NOTE);
    });

    it('says what the server says about its code above the form, since a code that is only read has no place for it', async () => {
      update.mockReturnValue(
        refusal(409, { code: 'supplier_category.code_locked', detail: 'The code of the Manufacturer category cannot be changed.', errors: { code: ['The code of the Manufacturer category cannot be changed.'] } }),
      );
      await open('edit', MANUFACTURER);

      buttonByName(dialog(), 'Save').click();

      await vi.waitFor(() => expect(textOf(dialog().querySelector('[role="alert"]') as Element)).toContain('The code of the Manufacturer category cannot be changed.'));
    });

    it('says what a name taken by another category is beside the name, as it does for any category', async () => {
      update.mockReturnValue(refusal(409, { code: 'supplier_category.name_taken', detail: 'Another supplier category already has this name.' }));
      await open('edit', MANUFACTURER);

      buttonByName(dialog(), 'Save').click();

      await vi.waitFor(() => expect(field('Name').getAttribute('aria-invalid')).toBe('true'));
    });

    it('is only looked at in a view: nothing to save', async () => {
      await open('view', MANUFACTURER);

      expect(textOf(dialog())).toContain('MANUFACTURER');
      expect(() => buttonByName(dialog(), 'Save')).toThrow();
    });
  });

  it('has no accessibility violations, for an ordinary category and for the Manufacturer one', async () => {
    await open('edit', STOCKIST);
    await expectNoAxeViolations(dialog());
    TestBed.inject(ModalService).closeAll();
    await vi.waitFor(() => expect(document.querySelector('[role="dialog"]')).toBeNull());

    await open('edit', MANUFACTURER);
    await expectNoAxeViolations(dialog());
  });
});
