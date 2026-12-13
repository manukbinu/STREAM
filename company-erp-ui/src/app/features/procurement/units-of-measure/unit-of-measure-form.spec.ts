import { HttpErrorResponse } from '@angular/common/http';
import { TestBed } from '@angular/core/testing';
import { ModalService, PERMISSION_CHECKER, type RecordModalData } from '@erp/ui';
import { lastValueFrom, of, throwError } from 'rxjs';
import { afterEach, beforeEach, vi } from 'vitest';
import { expectNoAxeViolations } from '../../../../testing/axe';
import { buttonByName, fieldByLabel, textOf, typeInto } from '../../../../testing/dom';
import { unitOfMeasureModal } from './unit-of-measure-modal';
import { UnitOfMeasureForm } from './unit-of-measure-form';
import type { UnitOfMeasure } from './unit-of-measure-models';
import { UnitsOfMeasureApi } from './units-of-measure-api';

const UNIT: UnitOfMeasure = { id: 7, code: 'KG', name: 'Kilogram', aliases: ['Kilo', 'Kgs'], isActive: true, isDeleted: false, version: 3 };

const refusal = (status: number, error: unknown) => throwError(() => new HttpErrorResponse({ status, error }));

describe('UnitOfMeasureForm', () => {
  const create = vi.fn();
  const update = vi.fn();

  beforeEach(() => {
    create.mockReset();
    update.mockReset();
    TestBed.configureTestingModule({
      providers: [
        { provide: UnitsOfMeasureApi, useValue: { create, update } },
        { provide: PERMISSION_CHECKER, useValue: { can: () => true } },
      ],
    });
  });

  afterEach(() => TestBed.inject(ModalService).closeAll());

  const dialog = () => document.querySelector('[role="dialog"]') as HTMLElement;
  const field = (label: string) => fieldByLabel(dialog(), label);
  const toggle = () => dialog().querySelector<HTMLInputElement>('input[role="switch"]') as HTMLInputElement;

  async function open(mode: 'create' | 'edit' | 'view', record: UnitOfMeasure | null = null) {
    const ref = TestBed.inject(ModalService).open<UnitOfMeasureForm, UnitOfMeasure, RecordModalData<UnitOfMeasure>>(UnitOfMeasureForm, {
      title: 'Unit of measure',
      mode,
      data: { id: record?.id ?? null, record },
    });
    await vi.waitFor(() => expect(dialog().querySelector('form')).not.toBeNull());
    return ref;
  }

  it('is added from the list with Save and New offered, and says who it is by its code', () => {
    expect(unitOfMeasureModal.saveAndNew).toBe(true);
    expect(unitOfMeasureModal.header('create', null)).toMatchObject({ title: 'Add unit of measure' });
    expect(unitOfMeasureModal.header('view', UNIT)).toMatchObject({ title: 'Unit of measure', recordLabel: 'KG', status: undefined });
    expect(unitOfMeasureModal.header('edit', { ...UNIT, isActive: false }).status).toEqual({ label: 'Inactive', tone: 'warning' });
    expect(unitOfMeasureModal.header('view', { ...UNIT, isDeleted: true }).status).toEqual({ label: 'Deleted', tone: 'neutral' });
  });

  it('starts active and empty, and asks for a code and a name', async () => {
    await open('create');

    expect(toggle().checked).toBe(true);
    expect(field('Code').value).toBe('');

    buttonByName(dialog(), 'Save').click();

    await vi.waitFor(() => expect(textOf(dialog())).toContain('Code is required.'));
    expect(textOf(dialog())).toContain('Name is required.');
    expect(create).not.toHaveBeenCalled();
  });

  it('sends a new unit with its other names, one to a line, trimmed, and without the blank lines', async () => {
    create.mockReturnValue(of(UNIT));
    const ref = await open('create');

    typeInto(field('Code'), ' KG ');
    typeInto(field('Name'), '  Kilogram ');
    typeInto(field('Other names'), '  Kilo \n\n  Kgs  \n');
    buttonByName(dialog(), 'Save').click();
    await lastValueFrom(ref.closed);

    expect(create).toHaveBeenCalledWith({ code: 'KG', name: 'Kilogram', aliases: ['Kilo', 'Kgs'], isActive: true });
  });

  it('sends an empty list when there are no other names, so that none is left to follow from a record that had some', async () => {
    create.mockReturnValue(of(UNIT));
    const ref = await open('create');

    typeInto(field('Code'), 'PCS');
    typeInto(field('Name'), 'Pieces');
    buttonByName(dialog(), 'Save').click();
    await lastValueFrom(ref.closed);

    expect(create.mock.calls[0][0].aliases).toEqual([]);
  });

  it('does not take a code with a space or a sign in it, or one that is too long', async () => {
    await open('create');

    typeInto(field('Code'), 'K G');
    typeInto(field('Name'), 'Kilogram');
    buttonByName(dialog(), 'Save').click();
    await vi.waitFor(() => expect(textOf(dialog())).toContain('Code is not in the expected format.'));

    typeInto(field('Code'), 'ABCDEFGHIJK');
    await vi.waitFor(() => expect(textOf(dialog())).toContain('Code must be at most 10 characters.'));
    expect(create).not.toHaveBeenCalled();
  });

  it('does not take more than twenty other names, or one that is too long', async () => {
    await open('create');
    typeInto(field('Code'), 'KG');
    typeInto(field('Name'), 'Kilogram');

    typeInto(field('Other names'), Array.from({ length: 21 }, (_, index) => `Name ${index}`).join('\n'));
    buttonByName(dialog(), 'Save').click();
    await vi.waitFor(() => expect(textOf(dialog())).toContain('There can be at most 20 other names, one on each line.'));

    typeInto(field('Other names'), 'x'.repeat(101));
    await vi.waitFor(() => expect(textOf(dialog())).toContain('Each name can have at most 100 characters.'));
    expect(create).not.toHaveBeenCalled();
  });

  it('shows the other names it has one to a line, and sends the whole unit with its version', async () => {
    update.mockReturnValue(of(UNIT));
    const ref = await open('edit', UNIT);

    expect(field('Code').value).toBe('KG');
    expect(field('Other names').value).toBe('Kilo\nKgs');
    typeInto(field('Name'), 'Kilogramme');
    buttonByName(dialog(), 'Save').click();
    await lastValueFrom(ref.closed);

    expect(update).toHaveBeenCalledWith(7, { code: 'KG', name: 'Kilogramme', aliases: ['Kilo', 'Kgs'], isActive: true, version: 3 });
  });

  it('takes the other names away by sending an empty list, not by leaving it out', async () => {
    update.mockReturnValue(of({ ...UNIT, aliases: [] }));
    const ref = await open('edit', UNIT);

    typeInto(field('Other names'), '');
    buttonByName(dialog(), 'Save').click();
    await lastValueFrom(ref.closed);

    expect(update.mock.calls[0][1]).toMatchObject({ aliases: [] });
  });

  it('puts a taken code, a taken name and a taken other name beside their boxes', async () => {
    await open('edit', UNIT);

    update.mockReturnValueOnce(refusal(409, { code: 'unit_of_measure.code_taken', detail: 'Another unit of measure already has this code, or goes by it as another name.' }));
    buttonByName(dialog(), 'Save').click();
    await vi.waitFor(() => expect(textOf(dialog())).toContain('Another unit of measure already has this code'));
    expect(field('Code').getAttribute('aria-invalid')).toBe('true');

    update.mockReturnValueOnce(refusal(409, { code: 'unit_of_measure.name_taken', detail: 'Another unit of measure already has this name, or goes by it as another name.' }));
    buttonByName(dialog(), 'Save').click();
    await vi.waitFor(() => expect(field('Name').getAttribute('aria-invalid')).toBe('true'));

    update.mockReturnValueOnce(refusal(409, { code: 'unit_of_measure.alias_taken', detail: 'Another unit of measure already has, or goes by, one of these names.' }));
    buttonByName(dialog(), 'Save').click();
    await vi.waitFor(() => expect(field('Other names').getAttribute('aria-invalid')).toBe('true'));
    expect(textOf(dialog())).toContain('Another unit of measure already has, or goes by, one of these names.');
  });

  it('is only looked at in a view: nothing to save, and its values are shown', async () => {
    await open('view', UNIT);

    expect(textOf(dialog())).toContain('Kilogram');
    expect(textOf(dialog())).toContain('Kilo');
    expect(() => buttonByName(dialog(), 'Save')).toThrow();
  });

  it('has no accessibility violations', async () => {
    await open('edit', UNIT);

    await expectNoAxeViolations(dialog());
  });
});
