import { HttpErrorResponse } from '@angular/common/http';
import { TestBed } from '@angular/core/testing';
import { ModalService, PERMISSION_CHECKER, type RecordModalData } from '@erp/ui';
import { lastValueFrom, of, throwError } from 'rxjs';
import { afterEach, beforeEach, vi } from 'vitest';
import { expectNoAxeViolations } from '../../../../testing/axe';
import { buttonByName, fieldByLabel, textOf, typeInto } from '../../../../testing/dom';
import { chipsOf, chooseMany, optionsOf } from '../../../../testing/multi-select';
import { ProductGroupsApi } from '../product-groups/product-groups-api';
import { ProductCertificateForm } from './product-certificate-form';
import { productCertificateModal } from './product-certificate-modal';
import type { ProductCertificate } from './product-certificate-models';
import { ProductCertificatesApi } from './product-certificates-api';

const transformers = { id: 12, number: '12', description: 'Transformers' };
const breathers = { id: 1220, number: '1220', description: 'Breathers' };
const gone = { id: 99, number: '99', description: 'Retired' };

const RECORD: ProductCertificate = {
  id: 7,
  code: 'CE',
  name: 'CE marking',
  description: 'Conforms to the directive.',
  remarks: 'Ask the factory.',
  mainGroups: [transformers, gone],
  subGroups: [breathers],
  isActive: true,
  isDeleted: false,
  version: 3,
};

const refusal = (status: number, error: unknown) => throwError(() => new HttpErrorResponse({ status, error }));

describe('ProductCertificateForm', () => {
  const create = vi.fn();
  const update = vi.fn();
  const options = vi.fn((level: 'main' | 'sub') =>
    of(
      level === 'main'
        ? [{ ...transformers, level: 'main' as const, mainGroup: null }]
        : [{ ...breathers, level: 'sub' as const, mainGroup: transformers }],
    ),
  );

  beforeEach(() => {
    create.mockReset();
    update.mockReset();
    TestBed.configureTestingModule({
      providers: [
        { provide: ProductCertificatesApi, useValue: { create, update } },
        { provide: ProductGroupsApi, useValue: { options } },
        { provide: PERMISSION_CHECKER, useValue: { can: () => true } },
      ],
    });
  });

  afterEach(() => TestBed.inject(ModalService).closeAll());

  const dialog = () => document.querySelector('[role="dialog"]') as HTMLElement;
  const field = (label: string) => fieldByLabel(dialog(), label);

  async function open(mode: 'create' | 'edit' | 'view', record: ProductCertificate | null = null) {
    const ref = TestBed.inject(ModalService).open<ProductCertificateForm, ProductCertificate, RecordModalData<ProductCertificate>>(ProductCertificateForm, {
      title: 'Product certificate',
      mode,
      data: { id: record?.id ?? null, record },
    });
    await vi.waitFor(() => expect(dialog().querySelector('form')).not.toBeNull());
    return ref;
  }

  it('is added from the list with Save and New offered, and says who it is by its code', () => {
    expect(productCertificateModal.saveAndNew).toBe(true);
    expect(productCertificateModal.header('create', null)).toMatchObject({ title: 'Add product certificate' });
    expect(productCertificateModal.header('view', RECORD)).toMatchObject({ title: 'Product certificate', recordLabel: 'CE', status: undefined });
    expect(productCertificateModal.header('edit', { ...RECORD, isActive: false }).status).toEqual({ label: 'Inactive', tone: 'warning' });
  });

  it('asks for a code and a name, and does not take a code with a space', async () => {
    await open('create');

    buttonByName(dialog(), 'Save').click();
    await vi.waitFor(() => expect(textOf(dialog())).toContain('Code is required.'));
    expect(textOf(dialog())).toContain('Name is required.');

    typeInto(field('Code'), 'C E');
    await vi.waitFor(() => expect(textOf(dialog())).toContain('Code is not in the expected format.'));
    expect(create).not.toHaveBeenCalled();
  });

  it('sends a new certificate trimmed, with its blank texts as nothing and the groups chosen', async () => {
    create.mockReturnValue(of(RECORD));
    const ref = await open('create');

    typeInto(field('Code'), ' CE ');
    typeInto(field('Name'), '  CE marking ');
    await chooseMany(dialog(), 'Main groups', 'Transformers');
    await chooseMany(dialog(), 'Sub groups', 'Breathers');
    buttonByName(dialog(), 'Save').click();
    await lastValueFrom(ref.closed);

    expect(create).toHaveBeenCalledWith({ code: 'CE', name: 'CE marking', description: null, remarks: null, mainGroupIds: [12], subGroupIds: [1220], isActive: true });
  });

  it('shows the groups it names, a switched-off one among them, and sends the whole record with its version', async () => {
    update.mockReturnValue(of(RECORD));
    const ref = await open('edit', RECORD);

    await vi.waitFor(() => expect(chipsOf(dialog(), 'Main groups')).toEqual(['12 — Transformers', '99 — Retired']));
    expect(chipsOf(dialog(), 'Sub groups')).toEqual(['1220 — Breathers']);
    typeInto(field('Name'), 'CE mark');
    buttonByName(dialog(), 'Save').click();
    await lastValueFrom(ref.closed);

    expect(update).toHaveBeenCalledWith(7, {
      code: 'CE',
      name: 'CE mark',
      description: 'Conforms to the directive.',
      remarks: 'Ask the factory.',
      mainGroupIds: [12, 99],
      subGroupIds: [1220],
      isActive: true,
      version: 3,
    });
  });

  it('offers the main groups and the sub groups apart', async () => {
    await open('create');

    expect((await optionsOf(dialog(), 'Main groups')).join()).toContain('12 — Transformers');
    expect((await optionsOf(dialog(), 'Sub groups')).join()).toContain('1220 — Breathers');
  });

  it('puts a taken code and a taken name beside their boxes', async () => {
    await open('edit', RECORD);

    update.mockReturnValueOnce(refusal(409, { code: 'product_certificate.code_taken', detail: 'Another certificate already has this code.' }));
    buttonByName(dialog(), 'Save').click();
    await vi.waitFor(() => expect(field('Code').getAttribute('aria-invalid')).toBe('true'));

    update.mockReturnValueOnce(refusal(409, { code: 'product_certificate.name_taken', detail: 'Another certificate already has this name.' }));
    buttonByName(dialog(), 'Save').click();
    await vi.waitFor(() => expect(field('Name').getAttribute('aria-invalid')).toBe('true'));
  });

  it('is only looked at in a view, with its remarks and no Save', async () => {
    await open('view', RECORD);

    expect(textOf(dialog())).toContain('CE marking');
    expect(textOf(dialog())).toContain('Ask the factory.');
    expect(() => buttonByName(dialog(), 'Save')).toThrow();
  });

  it('has no accessibility violations', async () => {
    await open('edit', RECORD);
    await vi.waitFor(() => expect(chipsOf(dialog(), 'Sub groups')).toHaveLength(1));

    await expectNoAxeViolations(dialog());
  });
});
