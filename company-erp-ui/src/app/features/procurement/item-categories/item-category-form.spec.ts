import { HttpErrorResponse } from '@angular/common/http';
import { TestBed } from '@angular/core/testing';
import { ModalService, PERMISSION_CHECKER, type RecordModalData } from '@erp/ui';
import { lastValueFrom, of, throwError } from 'rxjs';
import { afterEach, beforeEach, vi } from 'vitest';
import { expectNoAxeViolations } from '../../../../testing/axe';
import { buttonByName, fieldByLabel, textOf, typeInto } from '../../../../testing/dom';
import { ItemCategoriesApi } from './item-categories-api';
import { ItemCategoryForm } from './item-category-form';
import { itemCategoryModal } from './item-category-modal';
import type { ItemCategory } from './item-category-models';

const CATEGORY: ItemCategory = { id: 4, name: 'Fasteners', isActive: true, isDeleted: false, version: 6 };

describe('ItemCategoryForm', () => {
  const create = vi.fn();
  const update = vi.fn();

  beforeEach(() => {
    create.mockReset();
    update.mockReset();
    TestBed.configureTestingModule({
      providers: [
        { provide: ItemCategoriesApi, useValue: { create, update } },
        { provide: PERMISSION_CHECKER, useValue: { can: () => true } },
      ],
    });
  });

  afterEach(() => TestBed.inject(ModalService).closeAll());

  const dialog = () => document.querySelector('[role="dialog"]') as HTMLElement;
  const field = (label: string) => fieldByLabel(dialog(), label);
  const toggle = () => dialog().querySelector<HTMLInputElement>('input[role="switch"]') as HTMLInputElement;

  async function open(mode: 'create' | 'edit' | 'view', record: ItemCategory | null = null) {
    const ref = TestBed.inject(ModalService).open<ItemCategoryForm, ItemCategory, RecordModalData<ItemCategory>>(ItemCategoryForm, {
      title: 'Item category',
      mode,
      data: { id: record?.id ?? null, record },
    });
    await vi.waitFor(() => expect(dialog().querySelector('form')).not.toBeNull());
    return ref;
  }

  it('is added from the list with Save and New offered, and says who it is by its name', () => {
    expect(itemCategoryModal.saveAndNew).toBe(true);
    expect(itemCategoryModal.header('view', CATEGORY)).toMatchObject({ title: 'Item category', recordLabel: 'Fasteners' });
    expect(itemCategoryModal.header('edit', { ...CATEGORY, isActive: false }).status).toEqual({ label: 'Inactive', tone: 'warning' });
  });

  it('starts active and empty, and asks for a name', async () => {
    await open('create');

    expect(toggle().checked).toBe(true);
    buttonByName(dialog(), 'Save').click();

    await vi.waitFor(() => expect(textOf(dialog())).toContain('Name is required.'));
    expect(create).not.toHaveBeenCalled();
  });

  it('sends a new category by its name, trimmed', async () => {
    create.mockReturnValue(of(CATEGORY));
    const ref = await open('create');

    typeInto(field('Name'), '  Fasteners ');
    buttonByName(dialog(), 'Save').click();
    await lastValueFrom(ref.closed);

    expect(create).toHaveBeenCalledWith({ name: 'Fasteners', isActive: true });
  });

  it('does not take a name longer than a hundred characters', async () => {
    await open('create');

    typeInto(field('Name'), 'x'.repeat(101));
    buttonByName(dialog(), 'Save').click();

    await vi.waitFor(() => expect(textOf(dialog())).toContain('Name must be at most 100 characters.'));
    expect(create).not.toHaveBeenCalled();
  });

  it('sends the whole category with its version, as inactive when it was switched off', async () => {
    update.mockReturnValue(of(CATEGORY));
    const ref = await open('edit', CATEGORY);

    toggle().click();
    buttonByName(dialog(), 'Save').click();
    await lastValueFrom(ref.closed);

    expect(update).toHaveBeenCalledWith(4, { name: 'Fasteners', isActive: false, version: 6 });
  });

  it('puts a taken name beside its box', async () => {
    update.mockReturnValue(throwError(() => new HttpErrorResponse({ status: 409, error: { code: 'item_category.name_taken', detail: 'Another item category already has this name.' } })));
    await open('edit', CATEGORY);

    buttonByName(dialog(), 'Save').click();

    await vi.waitFor(() => expect(textOf(dialog())).toContain('Another item category already has this name.'));
    expect(field('Name').getAttribute('aria-invalid')).toBe('true');
  });

  it('is only looked at in a view: nothing to save', async () => {
    await open('view', CATEGORY);

    expect(textOf(dialog())).toContain('Fasteners');
    expect(() => buttonByName(dialog(), 'Save')).toThrow();
  });

  it('has no accessibility violations', async () => {
    await open('edit', CATEGORY);

    await expectNoAxeViolations(dialog());
  });
});
