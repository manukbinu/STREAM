import { HttpErrorResponse } from '@angular/common/http';
import { TestBed } from '@angular/core/testing';
import { CountryDirectory, EmirateDirectory } from '@erp/core';
import { ModalService, PERMISSION_CHECKER, type RecordModalData } from '@erp/ui';
import { lastValueFrom, of, throwError } from 'rxjs';
import { afterEach, beforeEach, vi } from 'vitest';
import { expectNoAxeViolations } from '../../../../testing/axe';
import { buttonByName, fieldByLabel, textOf, typeInto } from '../../../../testing/dom';
import { chooseOption } from '../../../../testing/financial';
import { ManufacturerForm } from './manufacturer-form';
import { manufacturerModal } from './manufacturer-modal';
import type { Manufacturer } from './manufacturer-models';
import { ManufacturersApi } from './manufacturers-api';

const MANUFACTURER: Manufacturer = { id: 9, code: '29010420', name: 'Acme Fasteners', countryCode: 'DE', emirateCode: null, aliases: ['Acme', 'ACME GmbH'], isActive: true, isDeleted: false, version: 2 };

const refusal = (status: number, error: unknown) => throwError(() => new HttpErrorResponse({ status, error }));

describe('ManufacturerForm', () => {
  const create = vi.fn();
  const update = vi.fn();
  /** Germany is no longer active: it is offered only to a manufacturer that already has it. */
  const options = vi.fn((current: string | null = null) => [
    { value: 'AE', label: 'United Arab Emirates', description: 'AE' },
    { value: 'GB', label: 'United Kingdom', description: 'GB' },
    ...(current === 'DE' ? [{ value: 'DE', label: 'Germany', description: 'DE' }] : []),
  ]);

  beforeEach(() => {
    create.mockReset();
    update.mockReset();
    options.mockClear();
    TestBed.configureTestingModule({
      providers: [
        { provide: ManufacturersApi, useValue: { create, update } },
        { provide: PERMISSION_CHECKER, useValue: { can: () => true } },
        { provide: CountryDirectory, useValue: { options, nameOf: (code: string | null) => code ?? '', reload: () => undefined } },
        {
          provide: EmirateDirectory,
          useValue: { options: () => [{ value: 'AUH', label: 'Abu Dhabi' }, { value: 'DXB', label: 'Dubai' }], nameOf: (code: string | null) => (code === 'DXB' ? 'Dubai' : (code ?? '')) },
        },
      ],
    });
  });

  afterEach(() => TestBed.inject(ModalService).closeAll());

  const dialog = () => document.querySelector('[role="dialog"]') as HTMLElement;
  const field = (label: string) => fieldByLabel(dialog(), label);
  const toggle = () => dialog().querySelector<HTMLInputElement>('input[role="switch"]') as HTMLInputElement;
  const hasSelect = (label: string) => [...dialog().querySelectorAll('erp-select')].some((select) => textOf(select).startsWith(label));

  async function open(mode: 'create' | 'edit' | 'view', record: Manufacturer | null = null) {
    const ref = TestBed.inject(ModalService).open<ManufacturerForm, Manufacturer, RecordModalData<Manufacturer>>(ManufacturerForm, {
      title: 'Manufacturer',
      mode,
      data: { id: record?.id ?? null, record },
    });
    await vi.waitFor(() => expect(dialog().querySelector('form')).not.toBeNull());
    return ref;
  }

  it('is added from the list with Save and New offered', () => {
    expect(manufacturerModal.saveAndNew).toBe(true);
  });

  it('starts active and empty, and asks for a name', async () => {
    await open('create');

    expect(toggle().checked).toBe(true);
    buttonByName(dialog(), 'Save').click();

    await vi.waitFor(() => expect(textOf(dialog())).toContain('Name is required.'));
    expect(create).not.toHaveBeenCalled();
  });

  it('sends a new manufacturer with no country when none is chosen, and an empty list of other names', async () => {
    create.mockReturnValue(of(MANUFACTURER));
    const ref = await open('create');

    typeInto(field('Name'), '  Acme Fasteners ');
    buttonByName(dialog(), 'Save').click();
    await lastValueFrom(ref.closed);

    expect(create).toHaveBeenCalledWith({ code: '', name: 'Acme Fasteners', countryCode: null, emirateCode: null, aliases: [], isActive: true });
  });

  it('sends the country that was chosen from the countries on offer, and the other names one to a line', async () => {
    create.mockReturnValue(of(MANUFACTURER));
    const ref = await open('create');

    typeInto(field('Name'), 'Acme Fasteners');
    await chooseOption(dialog(), 'Country', 'United Kingdom');
    typeInto(field('Other names'), 'Acme\n\n ACME Ltd \n');
    buttonByName(dialog(), 'Save').click();
    await lastValueFrom(ref.closed);

    expect(create).toHaveBeenCalledWith({ code: '', name: 'Acme Fasteners', countryCode: 'GB', emirateCode: null, aliases: ['Acme', 'ACME Ltd'], isActive: true });
  });

  it('asks for an emirate only in the United Arab Emirates, and sends it with that country', async () => {
    create.mockReturnValue(of(MANUFACTURER));
    const ref = await open('create');
    expect(hasSelect('Emirate')).toBe(false);

    typeInto(field('Name'), 'Gulf Valves');
    await chooseOption(dialog(), 'Country', 'United Arab Emirates');
    await vi.waitFor(() => expect(hasSelect('Emirate')).toBe(true));
    await chooseOption(dialog(), 'Emirate', 'Dubai');
    buttonByName(dialog(), 'Save').click();
    await lastValueFrom(ref.closed);

    expect(create).toHaveBeenCalledWith({ code: '', name: 'Gulf Valves', countryCode: 'AE', emirateCode: 'DXB', aliases: [], isActive: true });
  });

  it('is happy with no emirate in the United Arab Emirates, and sends none for any other country even after one was chosen', async () => {
    create.mockReturnValue(of(MANUFACTURER));
    const ref = await open('create');

    typeInto(field('Name'), 'Gulf Valves');
    await chooseOption(dialog(), 'Country', 'United Arab Emirates');
    await vi.waitFor(() => expect(hasSelect('Emirate')).toBe(true));
    await chooseOption(dialog(), 'Emirate', 'Abu Dhabi');
    await chooseOption(dialog(), 'Country', 'United Kingdom');
    await vi.waitFor(() => expect(hasSelect('Emirate')).toBe(false));
    buttonByName(dialog(), 'Save').click();
    await lastValueFrom(ref.closed);

    expect(create.mock.calls[0][0]).toMatchObject({ countryCode: 'GB', emirateCode: null });
  });

  it('shows the emirate a manufacturer in the Emirates already has, and sends it back unchanged', async () => {
    const local = { ...MANUFACTURER, countryCode: 'AE', emirateCode: 'DXB' };
    update.mockReturnValue(of(local));
    const ref = await open('edit', local);

    expect(hasSelect('Emirate')).toBe(true);
    expect(textOf(dialog())).toContain('Dubai');
    buttonByName(dialog(), 'Save').click();
    await lastValueFrom(ref.closed);

    expect(update.mock.calls[0][1]).toMatchObject({ countryCode: 'AE', emirateCode: 'DXB' });
  });

  it('does not take a name longer than two hundred characters, more than twenty other names, or one that is too long', async () => {
    await open('create');

    typeInto(field('Name'), 'x'.repeat(201));
    typeInto(field('Other names'), Array.from({ length: 21 }, (_, index) => `Name ${index}`).join('\n'));
    buttonByName(dialog(), 'Save').click();

    await vi.waitFor(() => expect(textOf(dialog())).toContain('Name must be at most 200 characters.'));
    expect(textOf(dialog())).toContain('There can be at most 20 other names, one on each line.');
    typeInto(field('Other names'), 'y'.repeat(101));
    await vi.waitFor(() => expect(textOf(dialog())).toContain('Each name can have at most 100 characters.'));
    expect(create).not.toHaveBeenCalled();
  });

  it('keeps the country the manufacturer has even though it is no longer offered, and sends it back with its version', async () => {
    update.mockReturnValue(of(MANUFACTURER));
    const ref = await open('edit', MANUFACTURER);

    expect(options).toHaveBeenCalledWith('DE');
    expect(textOf(dialog())).toContain('Germany');
    expect(field('Other names').value).toBe('Acme\nACME GmbH');
    buttonByName(dialog(), 'Save').click();
    await lastValueFrom(ref.closed);

    expect(update).toHaveBeenCalledWith(9, { code: '29010420', name: 'Acme Fasteners', countryCode: 'DE', emirateCode: null, aliases: ['Acme', 'ACME GmbH'], isActive: true, version: 2 });
  });

  it('takes the country away when it is cleared, by sending none', async () => {
    update.mockReturnValue(of({ ...MANUFACTURER, countryCode: null }));
    const ref = await open('edit', MANUFACTURER);

    dialog().querySelector<HTMLButtonElement>('erp-select .clear button')?.click();
    buttonByName(dialog(), 'Save').click();
    await lastValueFrom(ref.closed);

    expect(update.mock.calls[0][1]).toMatchObject({ countryCode: null });
  });

  describe('the Manufacturer ID', () => {
    it('is asked for first, as something a manufacturer need not have, and starts empty', async () => {
      await open('create');

      expect(field('Manufacturer ID').value).toBe('');
      expect(field('Manufacturer ID').maxLength).toBe(30);
      expect(field('Manufacturer ID').required).toBe(false);
      expect(textOf(dialog())).toContain('Optional. Letters, digits, hyphens or underscores.');
      const labels = [...dialog().querySelectorAll('label')].map((label) => textOf(label));
      expect(labels.indexOf('Manufacturer ID')).toBeLessThan(labels.findIndex((label) => label.startsWith('Name')));
    });

    it('sends the ID as it was typed, without the spaces round it', async () => {
      create.mockReturnValue(of(MANUFACTURER));
      const ref = await open('create');

      typeInto(field('Manufacturer ID'), '  29010420 ');
      typeInto(field('Name'), 'Acme Fasteners');
      buttonByName(dialog(), 'Save').click();
      await lastValueFrom(ref.closed);

      expect(create.mock.calls[0][0]).toMatchObject({ code: '29010420', name: 'Acme Fasteners' });
    });

    it('shows the ID a manufacturer has, and sends it back unchanged', async () => {
      update.mockReturnValue(of(MANUFACTURER));
      const ref = await open('edit', MANUFACTURER);

      expect(field('Manufacturer ID').value).toBe('29010420');
      buttonByName(dialog(), 'Save').click();
      await lastValueFrom(ref.closed);

      expect(update.mock.calls[0][1]).toMatchObject({ code: '29010420' });
    });

    it('sends an empty text, never nothing, for a manufacturer that has none, and for one whose ID was taken away, so that the server knows which is meant', async () => {
      update.mockReturnValue(of(MANUFACTURER));
      const ref = await open('edit', { ...MANUFACTURER, code: null });

      expect(field('Manufacturer ID').value).toBe('');
      buttonByName(dialog(), 'Save').click();
      await lastValueFrom(ref.closed);
      expect(update.mock.calls[0][1].code).toBe('');
      expect(update.mock.calls[0][1].code).not.toBeNull();

      update.mockClear();
      TestBed.inject(ModalService).closeAll();
      await vi.waitFor(() => expect(document.querySelector('[role="dialog"]')).toBeNull());
      const again = await open('edit', MANUFACTURER);
      typeInto(field('Manufacturer ID'), '   ');
      buttonByName(dialog(), 'Save').click();
      await lastValueFrom(again.closed);
      expect(update.mock.calls[0][1].code).toBe('');
    });

    it('does not take an ID with a space or a symbol in it, nor one longer than thirty characters', async () => {
      await open('create');
      typeInto(field('Name'), 'Acme Fasteners');

      typeInto(field('Manufacturer ID'), '2901 0420');
      buttonByName(dialog(), 'Save').click();
      await vi.waitFor(() => expect(textOf(dialog())).toContain('Manufacturer ID is not in the expected format.'));

      typeInto(field('Manufacturer ID'), '2901/0420');
      await vi.waitFor(() => expect(textOf(dialog())).toContain('Manufacturer ID is not in the expected format.'));

      typeInto(field('Manufacturer ID'), 'A'.repeat(31));
      await vi.waitFor(() => expect(textOf(dialog())).toContain('Manufacturer ID must be at most 30 characters.'));
      expect(create).not.toHaveBeenCalled();
    });

    it('takes letters, digits, hyphens and underscores', async () => {
      create.mockReturnValue(of(MANUFACTURER));
      const ref = await open('create');

      typeInto(field('Manufacturer ID'), 'ACME_20-01');
      typeInto(field('Name'), 'Acme Fasteners');
      buttonByName(dialog(), 'Save').click();
      await lastValueFrom(ref.closed);

      expect(create.mock.calls[0][0].code).toBe('ACME_20-01');
    });

    it('puts a taken ID beside its box', async () => {
      await open('edit', MANUFACTURER);

      update.mockReturnValueOnce(refusal(409, { code: 'manufacturer.code_taken', detail: 'Another manufacturer already has this ID.' }));
      buttonByName(dialog(), 'Save').click();

      await vi.waitFor(() => expect(textOf(dialog())).toContain('Another manufacturer already has this ID.'));
      expect(field('Manufacturer ID').getAttribute('aria-invalid')).toBe('true');
      expect(field('Name').getAttribute('aria-invalid')).not.toBe('true');
    });
  });

  it('puts a taken name and a taken other name beside their boxes', async () => {
    await open('edit', MANUFACTURER);

    update.mockReturnValueOnce(refusal(409, { code: 'manufacturer.name_taken', detail: 'Another manufacturer already has this name, or goes by it as another name.' }));
    buttonByName(dialog(), 'Save').click();
    await vi.waitFor(() => expect(textOf(dialog())).toContain('Another manufacturer already has this name'));
    expect(field('Name').getAttribute('aria-invalid')).toBe('true');

    update.mockReturnValueOnce(refusal(409, { code: 'manufacturer.alias_taken', detail: 'Another manufacturer already has, or goes by, one of these names.' }));
    buttonByName(dialog(), 'Save').click();
    await vi.waitFor(() => expect(field('Other names').getAttribute('aria-invalid')).toBe('true'));
    expect(textOf(dialog())).toContain('Another manufacturer already has, or goes by, one of these names.');
  });

  it('is only looked at in a view: nothing to save', async () => {
    await open('view', MANUFACTURER);

    expect(textOf(dialog())).toContain('Acme Fasteners');
    expect(() => buttonByName(dialog(), 'Save')).toThrow();
  });

  it('has no accessibility violations', async () => {
    await open('edit', MANUFACTURER);

    await expectNoAxeViolations(dialog());
  });
});
