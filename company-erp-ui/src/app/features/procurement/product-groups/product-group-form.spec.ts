import { HttpErrorResponse } from '@angular/common/http';
import { TestBed } from '@angular/core/testing';
import { ModalService, PERMISSION_CHECKER, type RecordModalData } from '@erp/ui';
import { lastValueFrom, of, throwError } from 'rxjs';
import { afterEach, beforeEach, vi } from 'vitest';
import { expectNoAxeViolations } from '../../../../testing/axe';
import { buttonByName, fieldByLabel, textOf, typeInto } from '../../../../testing/dom';
import { chooseOption } from '../../../../testing/financial';
import { ProductGroupForm } from './product-group-form';
import type { GroupReference, ProductGroup, ProductGroupOption } from './product-group-models';
import { productGroupModal } from './product-group-modal';
import { ProductGroupsApi } from './product-groups-api';

const WORKSHOP: GroupReference = { id: 10, number: '10', description: 'Workshop supplies' };
const SITE: GroupReference = { id: 20, number: '20', description: 'Site equipment' };
const CUTTING: GroupReference = { id: 11, number: '1010', description: 'Cutting tools' };

const MAIN_GROUPS: readonly ProductGroupOption[] = [
  { id: 10, level: 'main', number: '10', description: 'Workshop supplies', mainGroup: null },
  { id: 20, level: 'main', number: '20', description: 'Site equipment', mainGroup: null },
];
const SUB_GROUPS: readonly ProductGroupOption[] = [
  { id: 11, level: 'sub', number: '1010', description: 'Cutting tools', mainGroup: WORKSHOP },
  { id: 21, level: 'sub', number: '2010', description: 'Lifting', mainGroup: SITE },
];

const SAWS: ProductGroup = { id: 31, level: 'product', number: '101010', description: 'Hand saws', isActive: true, isDeleted: false, version: 6, parentId: 11, mainGroup: WORKSHOP, subGroup: CUTTING };
const CUTTING_TOOLS: ProductGroup = { id: 11, level: 'sub', number: '1010', description: 'Cutting tools', isActive: true, isDeleted: false, version: 3, parentId: 10, mainGroup: WORKSHOP, subGroup: null };
const WORKSHOP_SUPPLIES: ProductGroup = { id: 10, level: 'main', number: '10', description: 'Workshop supplies', isActive: true, isDeleted: false, version: 2, parentId: null, mainGroup: null, subGroup: null };

describe('ProductGroupForm', () => {
  const create = vi.fn();
  const update = vi.fn();
  const options = vi.fn<ProductGroupsApi['options']>();

  beforeEach(() => {
    create.mockReset();
    update.mockReset();
    options.mockReset().mockImplementation((level) => of(level === 'main' ? MAIN_GROUPS : SUB_GROUPS));
    TestBed.configureTestingModule({
      providers: [
        { provide: ProductGroupsApi, useValue: { create, update, options } },
        { provide: PERMISSION_CHECKER, useValue: { can: () => true } },
      ],
    });
  });

  afterEach(() => TestBed.inject(ModalService).closeAll());

  const dialog = () => document.querySelector('[role="dialog"]') as HTMLElement;
  const field = (label: string) => fieldByLabel(dialog(), label);
  const toggle = () => dialog().querySelector<HTMLInputElement>('input[role="switch"]') as HTMLInputElement;
  /** One of the three types, as the segmented control offers it. */
  const type = (name: string) => [...dialog().querySelectorAll<HTMLButtonElement>('[role="radio"]')].find((choice) => textOf(choice) === name);
  const select = (label: string) => [...dialog().querySelectorAll<HTMLElement>('erp-select')].find((candidate) => textOf(candidate).startsWith(label));
  const box = (label: string) => [...dialog().querySelectorAll<HTMLElement>('erp-text-input')].find((candidate) => textOf(candidate).startsWith(label));
  /** What a read-only box says: the main group that follows the sub group is shown as a value, never typed. */
  const shown = (label: string) => textOf(box(label) as HTMLElement);

  async function open(mode: 'create' | 'edit' | 'view', record: ProductGroup | null = null, saveAndNew = false) {
    const ref = TestBed.inject(ModalService).open<ProductGroupForm, ProductGroup, RecordModalData<ProductGroup>>(ProductGroupForm, {
      title: 'Product group',
      mode,
      saveAndNew,
      data: { id: record?.id ?? null, record },
    });
    await vi.waitFor(() => expect(dialog().querySelector('form')).not.toBeNull());
    return ref;
  }

  /** Chooses a type, and waits until the window shows what that type asks for. */
  async function choose(name: string, then: () => boolean) {
    type(name)?.click();
    await vi.waitFor(() => expect(then()).toBe(true));
  }

  describe('how it opens', () => {
    it('is added from the list with Save and New offered, and says who it is by its number', () => {
      expect(productGroupModal.saveAndNew).toBe(true);
      expect(productGroupModal.header('create', null).title).toBe('Add product group');
      expect(productGroupModal.header('edit', SAWS).title).toBe('Edit product group');
      expect(productGroupModal.header('view', SAWS)).toMatchObject({ title: 'Product group', recordLabel: '101010' });
      expect(productGroupModal.header('edit', { ...SAWS, isActive: false }).status).toEqual({ label: 'Inactive', tone: 'warning' });
      expect(productGroupModal.header('view', { ...SAWS, isDeleted: true }).status).toEqual({ label: 'Deleted', tone: 'neutral' });
    });

    it('starts as an active product group with nothing typed, and asks for the sub groups and the main groups to choose from', async () => {
      await open('create');

      expect(type('Product group')?.getAttribute('aria-checked')).toBe('true');
      expect(type('Sub group')?.getAttribute('aria-checked')).toBe('false');
      expect(toggle().checked).toBe(true);
      expect(field('Number').value).toBe('');
      expect(select('Sub group')).toBeTruthy();
      expect(options).toHaveBeenCalledWith('main');
      expect(options).toHaveBeenCalledWith('sub');
    });

    it('offers the three types, and says what each holds', async () => {
      await open('create');

      expect([...dialog().querySelectorAll('[role="radio"]')].map((choice) => textOf(choice))).toEqual(['Main group', 'Sub group', 'Product group']);
      expect(textOf(dialog())).toContain('A main group holds sub groups, and a sub group holds product groups.');
    });
  });

  describe('what each type sits under', () => {
    it('puts a product group under a sub group, offered by number with the main group it belongs to', async () => {
      await open('create');

      const trigger = select('Sub group')?.querySelector<HTMLButtonElement>('button[role="combobox"]');
      trigger?.click();
      await vi.waitFor(() => expect(document.querySelectorAll('.cdk-overlay-container [role="option"]').length).toBe(2));

      const offered = [...document.querySelectorAll('.cdk-overlay-container [role="option"]')].map((option) => textOf(option));
      expect(offered[0]).toContain('1010 — Cutting tools');
      expect(offered[0]).toContain('Main group 10 — Workshop supplies');
      expect(offered[1]).toContain('2010 — Lifting');
      expect(offered[1]).toContain('Main group 20 — Site equipment');
      expect(select('Main group')).toBeUndefined();
    });

    it('shows the main group that follows the sub group chosen, as a value that cannot be typed', async () => {
      await open('create');
      expect(shown('Main group')).toContain('—');

      await chooseOption(dialog(), 'Sub group', '2010');

      await vi.waitFor(() => expect(shown('Main group')).toContain('20 — Site equipment'));
      // A value to read: there is no box to type in.
      expect(box('Main group')?.querySelector('input, textarea')).toBeNull();
    });

    it('puts a sub group under a main group, and asks for it by that name', async () => {
      await open('create');

      await choose('Sub group', () => select('Main group') !== undefined);

      expect(select('Sub group')).toBeUndefined();
      // The main group is chosen here, not shown beside a sub group.
      expect(box('Main group')).toBeUndefined();
      await chooseOption(dialog(), 'Main group', 'Site equipment');
      await vi.waitFor(() => expect(textOf(select('Main group') as HTMLElement)).toContain('20 — Site equipment'));
    });

    it('puts a main group under nothing: no group is asked for', async () => {
      await open('create');

      await choose('Main group', () => select('Sub group') === undefined);

      expect(select('Main group')).toBeUndefined();
      expect(dialog().querySelector('button[role="combobox"]')).toBeNull();
    });

    it('forgets the group that was chosen when the type is changed, because the next type sits under another kind of group', async () => {
      await open('create');
      await chooseOption(dialog(), 'Sub group', '1010');
      await vi.waitFor(() => expect(textOf(select('Sub group') as HTMLElement)).toContain('1010 — Cutting tools'));

      await choose('Sub group', () => select('Main group') !== undefined);

      expect(textOf(select('Main group') as HTMLElement)).toContain('Choose a main group');
      expect(textOf(select('Main group') as HTMLElement)).not.toContain('1010');
    });
  });

  describe('saving a new group', () => {
    it('asks for a number, a description and the group it sits under', async () => {
      await open('create');

      buttonByName(dialog(), 'Save').click();

      await vi.waitFor(() => expect(textOf(dialog())).toContain('Number is required.'));
      expect(textOf(dialog())).toContain('Description is required.');
      expect(textOf(select('Sub group') as HTMLElement)).toContain('This field is required.');
      expect(create).not.toHaveBeenCalled();
    });

    it('asks for no group above a main group', async () => {
      await open('create');
      await choose('Main group', () => select('Sub group') === undefined);

      buttonByName(dialog(), 'Save').click();

      await vi.waitFor(() => expect(textOf(dialog())).toContain('Number is required.'));
      expect(textOf(dialog())).not.toContain('This field is required.');
      expect(create).not.toHaveBeenCalled();
    });

    it('does not take a number longer than twenty characters or a description longer than five hundred', async () => {
      await open('create');

      typeInto(field('Number'), '1'.repeat(21));
      typeInto(field('Description'), 'x'.repeat(501));
      buttonByName(dialog(), 'Save').click();

      await vi.waitFor(() => expect(textOf(dialog())).toContain('Number must be at most 20 characters.'));
      expect(textOf(dialog())).toContain('Description must be at most 500 characters.');
      expect(create).not.toHaveBeenCalled();
    });

    it('sends a product group with its sub group, the words trimmed', async () => {
      create.mockReturnValue(of(SAWS));
      const ref = await open('create');

      typeInto(field('Number'), ' 101010 ');
      typeInto(field('Description'), '  Hand saws ');
      await chooseOption(dialog(), 'Sub group', '1010');
      buttonByName(dialog(), 'Save').click();
      await lastValueFrom(ref.closed);

      expect(create).toHaveBeenCalledWith({ level: 'product', number: '101010', description: 'Hand saws', parentId: 11, isActive: true });
    });

    it('sends a sub group with its main group', async () => {
      create.mockReturnValue(of(CUTTING_TOOLS));
      const ref = await open('create');

      await choose('Sub group', () => select('Main group') !== undefined);
      typeInto(field('Number'), '2020');
      typeInto(field('Description'), 'Measuring');
      await chooseOption(dialog(), 'Main group', 'Site equipment');
      buttonByName(dialog(), 'Save').click();
      await lastValueFrom(ref.closed);

      expect(create).toHaveBeenCalledWith({ level: 'sub', number: '2020', description: 'Measuring', parentId: 20, isActive: true });
    });

    it('sends a main group with no group above it, as inactive when it was switched off', async () => {
      create.mockReturnValue(of(WORKSHOP_SUPPLIES));
      const ref = await open('create');

      await choose('Main group', () => select('Sub group') === undefined);
      typeInto(field('Number'), '30');
      typeInto(field('Description'), 'Safety');
      toggle().click();
      buttonByName(dialog(), 'Save').click();
      await lastValueFrom(ref.closed);

      expect(create).toHaveBeenCalledWith({ level: 'main', number: '30', description: 'Safety', parentId: null, isActive: false });
    });

    it('keeps the type and the group above it when Save and New starts the next one, and clears what was typed', async () => {
      create.mockReturnValue(of(CUTTING_TOOLS));
      await open('create', null, true);
      await choose('Sub group', () => select('Main group') !== undefined);
      await chooseOption(dialog(), 'Main group', 'Site equipment');
      typeInto(field('Number'), '2020');
      typeInto(field('Description'), 'Measuring');
      // A person's typing is on the screen before they can press anything.
      TestBed.tick();

      buttonByName(dialog(), 'Save and New').click();

      await vi.waitFor(() => expect(create).toHaveBeenCalledOnce());
      await vi.waitFor(() => expect(field('Number').value).toBe(''));
      expect(field('Description').value).toBe('');
      expect(type('Sub group')?.getAttribute('aria-checked')).toBe('true');
      expect(textOf(select('Main group') as HTMLElement)).toContain('20 — Site equipment');
    });
  });

  describe('changing a group', () => {
    it('sends the whole group with its version, and its type, which it keeps', async () => {
      update.mockReturnValue(of(SAWS));
      const ref = await open('edit', SAWS);

      typeInto(field('Description'), 'Hand saws and blades');
      buttonByName(dialog(), 'Save').click();
      await lastValueFrom(ref.closed);

      expect(update).toHaveBeenCalledWith(31, { level: 'product', number: '101010', description: 'Hand saws and blades', parentId: 11, isActive: true, version: 6 });
    });

    it('shows the type and does not offer to change it', async () => {
      await open('edit', SAWS);

      expect(dialog().querySelectorAll('[role="radio"]')).toHaveLength(0);
      expect(textOf(dialog().querySelector('erp-segmented-control') as HTMLElement)).toContain('Product group');
    });

    it('may be moved under another group of the same kind', async () => {
      update.mockReturnValue(of(SAWS));
      const ref = await open('edit', SAWS);

      await chooseOption(dialog(), 'Sub group', '2010');
      buttonByName(dialog(), 'Save').click();
      await lastValueFrom(ref.closed);

      expect(update).toHaveBeenCalledWith(31, expect.objectContaining({ parentId: 21, version: 6 }));
    });

    it('asks only for the groups it can sit under: the sub groups for a product group, the main groups for a sub group, none for a main group', async () => {
      await open('edit', SAWS);
      expect(options.mock.calls).toEqual([['sub']]);
      TestBed.inject(ModalService).closeAll();
      await vi.waitFor(() => expect(document.querySelector('[role="dialog"]')).toBeNull());

      options.mockClear();
      await open('edit', CUTTING_TOOLS);
      expect(options.mock.calls).toEqual([['main']]);
      TestBed.inject(ModalService).closeAll();
      await vi.waitFor(() => expect(document.querySelector('[role="dialog"]')).toBeNull());

      options.mockClear();
      await open('edit', WORKSHOP_SUPPLIES);
      expect(options).not.toHaveBeenCalled();
      expect(dialog().querySelector('button[role="combobox"]')).toBeNull();
    });

    it('still shows the sub group a product group sits under after that was switched off and is no longer offered', async () => {
      const retired: GroupReference = { id: 99, number: '3010', description: 'Retired range' };
      await open('edit', { ...SAWS, parentId: 99, subGroup: retired, mainGroup: SITE });

      expect(textOf(select('Sub group') as HTMLElement)).toContain('3010 — Retired range');
      expect(shown('Main group')).toContain('20 — Site equipment');
    });

    it('sends the group it sits under unchanged when that is no longer offered', async () => {
      update.mockReturnValue(of(SAWS));
      const retired: GroupReference = { id: 99, number: '3010', description: 'Retired range' };
      const ref = await open('edit', { ...SAWS, parentId: 99, subGroup: retired });

      buttonByName(dialog(), 'Save').click();
      await lastValueFrom(ref.closed);

      expect(update).toHaveBeenCalledWith(31, expect.objectContaining({ parentId: 99 }));
    });
  });

  describe('looking at a group', () => {
    it('shows it with the groups above it, asks for no options and has nothing to save', async () => {
      await open('view', SAWS);

      expect(textOf(dialog())).toContain('101010');
      expect(textOf(dialog())).toContain('Hand saws');
      expect(textOf(dialog())).toContain('1010 — Cutting tools');
      expect(textOf(dialog())).toContain('10 — Workshop supplies');
      expect(options).not.toHaveBeenCalled();
      expect(() => buttonByName(dialog(), 'Save')).toThrow();
    });
  });

  describe('what the server says', () => {
    const refusal = (code: string, detail: string, status = 409) => throwError(() => new HttpErrorResponse({ status, error: { code, detail } }));

    it('puts a taken number beside its box', async () => {
      update.mockReturnValue(refusal('product_group.number_taken', 'Another product group already has this number.'));
      await open('edit', SAWS);

      buttonByName(dialog(), 'Save').click();

      await vi.waitFor(() => expect(textOf(dialog())).toContain('Another product group already has this number.'));
      expect(field('Number').getAttribute('aria-invalid')).toBe('true');
    });

    it('puts what is wrong with the group above beside its box', async () => {
      update.mockReturnValue(refusal('product_group.parent_unavailable', 'This sub group cannot be chosen.', 400));
      await open('edit', SAWS);

      buttonByName(dialog(), 'Save').click();

      await vi.waitFor(() => expect(textOf(dialog())).toContain('This sub group cannot be chosen.'));
      expect(select('Sub group')?.querySelector('button[role="combobox"]')?.getAttribute('aria-invalid')).toBe('true');
    });

    it('goes on, with nothing to choose from, when the groups it could sit under cannot be read', async () => {
      options.mockReturnValue(throwError(() => new HttpErrorResponse({ status: 500 })));

      await open('create');

      expect(select('Sub group')).toBeTruthy();
      expect(dialog().querySelector('form')).not.toBeNull();
    });
  });

  describe('accessibility', () => {
    it('has no violations when it adds a product group', async () => {
      await open('create');

      await expectNoAxeViolations(dialog());
    });

    it('has no violations when it adds a sub group, or shows a group', async () => {
      await open('create');
      await choose('Sub group', () => select('Main group') !== undefined);
      await expectNoAxeViolations(dialog());
      TestBed.inject(ModalService).closeAll();
      await vi.waitFor(() => expect(document.querySelector('[role="dialog"]')).toBeNull());

      await open('view', SAWS);
      await expectNoAxeViolations(dialog());
    });

    it('has no violations when it changes a group', async () => {
      await open('edit', SAWS);

      await expectNoAxeViolations(dialog());
    });
  });
});
