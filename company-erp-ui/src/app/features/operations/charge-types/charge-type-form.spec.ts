import { TestBed } from '@angular/core/testing';
import { ApiError } from '@erp/core';
import { ModalService, PERMISSION_CHECKER, type RecordModalData } from '@erp/ui';
import { lastValueFrom, of, throwError } from 'rxjs';
import { afterEach, beforeEach, vi } from 'vitest';
import { expectNoAxeViolations } from '../../../../testing/axe';
import { buttonByName, fieldByLabel, textOf, typeInto } from '../../../../testing/dom';
import { wordsUnder } from '../../../../testing/item-lines';
import { OPERATIONS_PERMISSIONS } from '../permissions';
import { ChargeTypeForm } from './charge-type-form';
import { chargeTypeModal } from './charge-type-modal';
import type { ChargeType } from './charge-type-models';
import { ChargeTypesApi } from './charge-types-api';

const SHIPPING: ChargeType = { id: 1, code: 'SHIP', name: 'Shipping', description: 'Freight to the place of delivery.', isActive: true, isDeleted: false, version: 3 };

describe('ChargeTypeForm', () => {
  const create = vi.fn<ChargeTypesApi['create']>();
  const update = vi.fn<ChargeTypesApi['update']>();
  let allowed: (code: string) => boolean = () => true;

  beforeEach(() => {
    create.mockReset().mockReturnValue(of(SHIPPING));
    update.mockReset().mockReturnValue(of(SHIPPING));
    allowed = () => true;
    TestBed.configureTestingModule({
      providers: [
        { provide: ChargeTypesApi, useValue: { create, update } },
        { provide: PERMISSION_CHECKER, useValue: { can: (code: string) => allowed(code) } },
      ],
    });
  });

  afterEach(() => TestBed.inject(ModalService).closeAll());

  const dialog = () => document.querySelector('[role="dialog"]') as HTMLElement;
  const field = (label: string) => fieldByLabel(dialog(), label) as HTMLInputElement;
  const save = () => buttonByName(dialog(), 'Save').click();

  async function open(mode: 'create' | 'edit' | 'view', record: ChargeType | null = null) {
    const ref = TestBed.inject(ModalService).open<ChargeTypeForm, ChargeType, RecordModalData<ChargeType>>(ChargeTypeForm, { title: 'Charge type', mode, data: { id: record?.id ?? null, record } });
    await vi.waitFor(() => expect(dialog().querySelector('form')).not.toBeNull());
    return ref;
  }

  it('adds one from its code, name and description, trimmed, active', async () => {
    const ref = await open('create');
    await expectNoAxeViolations(dialog());

    typeInto(field('Code'), ' DEMUR ');
    typeInto(field('Name'), ' Demurrage ');
    typeInto(field('Description'), '   ');
    save();
    await lastValueFrom(ref.closed);

    expect(create).toHaveBeenCalledExactlyOnceWith({ code: 'DEMUR', name: 'Demurrage', description: null, isActive: true });
  });

  it('asks for a code and a name, and says which characters a code can have', async () => {
    await open('create');

    save();
    await vi.waitFor(() => expect(wordsUnder(field('Code'))).toBe('Code is required.'));
    expect(wordsUnder(field('Name'))).toBe('Name is required.');

    typeInto(field('Code'), 'SEA FREIGHT');
    save();
    await vi.waitFor(() => expect(wordsUnder(field('Code'))).not.toBe('Code is required.'));
    expect(field('Code').getAttribute('aria-invalid')).toBe('true');
    expect(create).not.toHaveBeenCalled();
  });

  it('sends a change with the version it was read with', async () => {
    const ref = await open('edit', SHIPPING);
    expect(field('Code').value).toBe('SHIP');

    typeInto(field('Name'), 'Freight');
    save();
    await lastValueFrom(ref.closed);

    expect(update).toHaveBeenCalledExactlyOnceWith(1, { code: 'SHIP', name: 'Freight', description: 'Freight to the place of delivery.', isActive: true, version: 3 });
  });

  it('puts a code or a name that is taken beside its box', async () => {
    update.mockReturnValueOnce(throwError(() => new ApiError(409, 'charge_type.code_taken', 'Another charge type has this code.')));
    update.mockReturnValueOnce(throwError(() => new ApiError(409, 'charge_type.name_taken', 'Another charge type has this name.')));
    await open('edit', SHIPPING);

    typeInto(field('Code'), 'HAND');
    save();
    await vi.waitFor(() => expect(wordsUnder(field('Code'))).toBe('Another charge type has this code.'));

    typeInto(field('Code'), 'FREIGHT');
    save();
    await vi.waitFor(() => expect(wordsUnder(field('Name'))).toBe('Another charge type has this name.'));
  });

  it('is only looked at in a view, and changed from there by who may', async () => {
    const ref = await open('view', SHIPPING);
    expect(textOf(dialog())).toContain('Freight to the place of delivery.');
    expect(() => buttonByName(dialog(), 'Save')).toThrow();
    expect(buttonByName(dialog(), 'Edit')).toBeInstanceOf(HTMLButtonElement);
    ref.close();
    await vi.waitFor(() => expect(dialog()).toBeNull());

    allowed = (code) => code === OPERATIONS_PERMISSIONS.chargeType.view;
    await open('view', SHIPPING);
    expect(() => buttonByName(dialog(), 'Edit')).toThrow();
  });

  it('opens in a window headed with what is done, and says of one that it is switched off or deleted', () => {
    const header = chargeTypeModal.header;

    expect(header('create', null)).toMatchObject({ title: 'Add charge type', status: undefined });
    expect(header('edit', SHIPPING)).toMatchObject({ title: 'Edit charge type', recordLabel: 'Shipping', status: undefined });
    expect(header('view', { ...SHIPPING, isActive: false })).toMatchObject({ title: 'Charge type', status: { label: 'Inactive' } });
    expect(header('view', { ...SHIPPING, isDeleted: true })).toMatchObject({ status: { label: 'Deleted' } });
  });
});
