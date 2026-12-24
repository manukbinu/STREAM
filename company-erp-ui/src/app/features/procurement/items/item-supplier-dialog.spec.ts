import { HttpErrorResponse } from '@angular/common/http';
import { TestBed } from '@angular/core/testing';
import type { ApprovalDetail } from '@erp/core';
import { ModalService } from '@erp/ui';
import { lastValueFrom, of, throwError } from 'rxjs';
import { afterEach, beforeEach, vi } from 'vitest';
import { expectNoAxeViolations } from '../../../../testing/axe';
import { buttonByName, textOf, typeInto } from '../../../../testing/dom';
import { chooseOption } from '../../../../testing/financial';
import type { ItemSupplierDetail } from './item-models';
import { ItemSupplierDialog, type ItemSupplierDialogData } from './item-supplier-dialog';
import { ItemsApi } from './items-api';

const ACME = { id: 6, code: '29010420', name: 'Acme Fasteners', countryCode: 'DE' };
const BOLT = { id: 7, code: null, name: 'Bolt & Co', countryCode: null };
const CARRIER = { id: 8, code: '29010422', name: 'NORTHWIND CONTROLS CORP.', countryCode: 'US' };

const supplier = (approvals: readonly ApprovalDetail[] = []): ItemSupplierDetail => ({ id: 3, code: 'SED-S003', name: 'Example Supplies LLC', approvals });
const ACME_APPROVAL: ApprovalDetail = { manufacturerId: 6, manufacturer: '29010420 · Acme Fasteners', remarks: 'Migrated' };
const LOCAL_APPROVAL: ApprovalDetail = { manufacturerId: null, manufacturer: null, remarks: null };

const refusal = (status: number, error: unknown) => throwError(() => new HttpErrorResponse({ status, error }));

describe('ItemSupplierDialog', () => {
  const manufacturersOfSupplier = vi.fn();

  beforeEach(() => {
    manufacturersOfSupplier.mockReset().mockReturnValue(of([ACME, BOLT, CARRIER]));
    TestBed.configureTestingModule({ providers: [{ provide: ItemsApi, useValue: { manufacturersOfSupplier } }] });
  });

  afterEach(() => TestBed.inject(ModalService).closeAll());

  const dialog = () => document.querySelector('[role="dialog"]') as HTMLElement;
  const rows = () => [...dialog().querySelectorAll('tbody tr')].map((row) => [...row.querySelectorAll('th, td')].slice(0, 2).map((cell) => textOf(cell)));
  /** The box a row's remark is typed in: it is named for a screen reader by whose it is, since its column says what it is. */
  const remarks = (manufacturer: string) => dialog().querySelector<HTMLInputElement>(`input[aria-label="Remarks for ${manufacturer}"]`) as HTMLInputElement;

  async function open(held: ItemSupplierDetail = supplier()) {
    const ref = TestBed.inject(ModalService).open<ItemSupplierDialog, readonly ApprovalDetail[], ItemSupplierDialogData>(ItemSupplierDialog, {
      title: 'Approved for: SED-S003',
      mode: 'edit',
      size: 'lg',
      data: { supplier: held },
    });
    await vi.waitFor(() => expect(dialog().querySelector('form')).not.toBeNull());
    return ref;
  }

  /** The options the box offers, as a person reads them (the label, and with `descriptions` the line under it), with the box shut again. */
  async function offered(descriptions = false): Promise<string[]> {
    const trigger = [...dialog().querySelectorAll<HTMLButtonElement>('button[role="combobox"]')].find((each) => textOf(each.closest('erp-select') as HTMLElement).startsWith('Add what it is approved for'));
    trigger?.click();
    await vi.waitFor(() => expect(document.querySelectorAll('.cdk-overlay-container [role="listbox"] [role="option"]').length).toBeGreaterThan(0));
    const options = [...document.querySelectorAll('.cdk-overlay-container [role="listbox"] [role="option"]')].map((option) =>
      textOf((descriptions ? option : (option.querySelector('.option-label') as Element)) ?? option),
    );
    trigger?.dispatchEvent(new KeyboardEvent('keydown', { key: 'Escape', bubbles: true }));
    await vi.waitFor(() => expect(document.querySelectorAll('.cdk-overlay-container [role="listbox"]').length).toBe(0));
    return options;
  }

  describe('what it shows', () => {
    it('asks for the manufacturers the supplier deals in, by its id, and for nothing else', async () => {
      await open();

      expect(manufacturersOfSupplier).toHaveBeenCalledExactlyOnceWith(3);
    });

    it('says that only the manufacturers the supplier deals in can be chosen, and that a supplier that is itself a manufacturer can be approved for its own make', async () => {
      await open();

      expect(textOf(dialog())).toContain('Only the manufacturers this supplier deals in can be chosen: say so on its own window, on the Supplies tab.');
      expect(textOf(dialog())).toContain('A supplier that is itself a manufacturer can also be approved for its own make.');
    });

    it('offers a supplier that is itself a manufacturer its own make among what it deals in, as the server lists it', async () => {
      // The server lists a manufacturer's own make beside the makes it also deals in, so the supplier "29010420 · Acme Fasteners" can be approved for itself.
      manufacturersOfSupplier.mockReturnValue(of([ACME, BOLT]));
      await open({ id: 6, code: '29010420', name: 'Acme Fasteners', approvals: [] });

      expect(await offered()).toEqual(['Local manufacture', '29010420 · Acme Fasteners', 'Bolt & Co']);
    });

    it('says that nothing is stated while there is nothing approved, which is allowed', async () => {
      await open();

      expect(textOf(dialog())).toContain('Not stated');
      expect(textOf(dialog())).toContain('That is allowed.');
    });

    it('lists what the supplier is approved for as a small table: the manufacturer by its label, local manufacture, and the remark each', async () => {
      await open(supplier([ACME_APPROVAL, { ...LOCAL_APPROVAL, remarks: 'Our yard' }]));

      expect([...dialog().querySelectorAll('thead th')].map((heading) => textOf(heading))).toEqual(['Manufacturer', 'Remarks', 'Actions']);
      expect(rows()).toEqual([
        ['29010420 · Acme Fasteners', ''],
        ['Local manufacture', ''],
      ]);
      expect(remarks('29010420 · Acme Fasteners').value).toBe('Migrated');
      expect(remarks('Local manufacture').value).toBe('Our yard');
    });

    it('offers local manufacture first and then the manufacturers the supplier deals in that are not in the table, each by its label with its country', async () => {
      await open(supplier([ACME_APPROVAL]));

      expect(await offered()).toEqual(['Local manufacture', 'Bolt & Co', '29010422 · NORTHWIND CONTROLS CORP.']);
    });

    it('says the country of a manufacturer under its label, and nothing under one that has none', async () => {
      await open();

      expect(await offered(true)).toEqual(['Local manufacture', '29010420 · Acme FastenersDE', 'Bolt & Co', '29010422 · NORTHWIND CONTROLS CORP.US']);
    });

    it('offers local manufacture on its own while the supplier is not said to deal in any manufacturer, and says so', async () => {
      manufacturersOfSupplier.mockReturnValue(of([]));
      await open();

      expect(await offered()).toEqual(['Local manufacture']);
    });
  });

  describe('adding', () => {
    it('puts the manufacturer that is chosen in the table with no remark, and does not offer it again', async () => {
      await open();

      await chooseOption(dialog(), 'Add what it is approved for', '29010422 · NORTHWIND CONTROLS CORP.');

      await vi.waitFor(() => expect(rows()).toEqual([['29010422 · NORTHWIND CONTROLS CORP.', '']]));
      expect(remarks('29010422 · NORTHWIND CONTROLS CORP.').value).toBe('');
      expect(await offered()).toEqual(['Local manufacture', '29010420 · Acme Fasteners', 'Bolt & Co']);
    });

    it('empties the box after each choice, so that the next is made from an empty box', async () => {
      await open();

      await chooseOption(dialog(), 'Add what it is approved for', 'Bolt & Co');
      await vi.waitFor(() => expect(rows()).toHaveLength(1));

      const box = [...dialog().querySelectorAll('erp-select')].find((each) => textOf(each).startsWith('Add what it is approved for')) as HTMLElement;
      await vi.waitFor(() => expect(textOf(box.querySelector('button[role="combobox"]') as Element)).toContain('Choose a manufacturer, or local manufacture'));
    });

    it('takes local manufacture once: it is not offered again', async () => {
      await open();

      await chooseOption(dialog(), 'Add what it is approved for', 'Local manufacture');

      await vi.waitFor(() => expect(rows()).toEqual([['Local manufacture', '']]));
      expect(await offered()).toEqual(['29010420 · Acme Fasteners', 'Bolt & Co', '29010422 · NORTHWIND CONTROLS CORP.']);
    });

    it('keeps what was chosen in the order it was chosen in', async () => {
      await open();

      await chooseOption(dialog(), 'Add what it is approved for', 'Bolt & Co');
      await vi.waitFor(() => expect(rows()).toHaveLength(1));
      await chooseOption(dialog(), 'Add what it is approved for', 'Local manufacture');
      await vi.waitFor(() => expect(rows()).toHaveLength(2));
      await chooseOption(dialog(), 'Add what it is approved for', '29010420');
      await vi.waitFor(() => expect(rows()).toHaveLength(3));

      expect(rows().map((row) => row[0])).toEqual(['Bolt & Co', 'Local manufacture', '29010420 · Acme Fasteners']);
    });
  });

  describe('changing', () => {
    it('takes a row away with its action, which says whose it is', async () => {
      await open(supplier([ACME_APPROVAL, LOCAL_APPROVAL]));

      buttonByName(dialog(), 'Remove, 29010420 · Acme Fasteners').click();

      await vi.waitFor(() => expect(rows()).toEqual([['Local manufacture', '']]));
      expect(await offered()).toContain('29010420 · Acme Fasteners');
    });

    it('takes a remark of at most five hundred characters, which the box does not let be more', async () => {
      await open(supplier([ACME_APPROVAL]));

      expect(remarks('29010420 · Acme Fasteners').maxLength).toBe(500);
    });
  });

  describe('saving', () => {
    it('closes with what is in the table, in its order, with the remarks as they were typed', async () => {
      const ref = await open(supplier([ACME_APPROVAL]));
      await chooseOption(dialog(), 'Add what it is approved for', 'Local manufacture');
      await vi.waitFor(() => expect(rows()).toHaveLength(2));
      typeInto(remarks('Local manufacture'), 'Made in our yard');
      typeInto(remarks('29010420 · Acme Fasteners'), 'Migrated, checked in 2026');

      buttonByName(dialog(), 'Save').click();
      const saved = await lastValueFrom(ref.closed);

      expect(saved).toEqual([
        { manufacturerId: 6, manufacturer: '29010420 · Acme Fasteners', remarks: 'Migrated, checked in 2026' },
        { manufacturerId: null, manufacturer: null, remarks: 'Made in our yard' },
      ]);
    });

    it('takes a remark of nothing but spaces for none, and keeps the words as they were typed otherwise, without the spaces round them', async () => {
      const ref = await open(supplier([ACME_APPROVAL, { manufacturerId: 7, manufacturer: 'Bolt & Co', remarks: null }]));
      typeInto(remarks('29010420 · Acme Fasteners'), '    ');
      typeInto(remarks('Bolt & Co'), '  Checked  ');

      buttonByName(dialog(), 'Save').click();
      const saved = await lastValueFrom(ref.closed);

      expect(saved).toEqual([
        { manufacturerId: 6, manufacturer: '29010420 · Acme Fasteners', remarks: null },
        { manufacturerId: 7, manufacturer: 'Bolt & Co', remarks: 'Checked' },
      ]);
    });

    it('closes with nothing at all when everything was taken away, which says that nothing is stated', async () => {
      const ref = await open(supplier([ACME_APPROVAL]));
      buttonByName(dialog(), 'Remove, 29010420 · Acme Fasteners').click();
      await vi.waitFor(() => expect(textOf(dialog())).toContain('Not stated'));

      buttonByName(dialog(), 'Save').click();

      expect(await lastValueFrom(ref.closed)).toEqual([]);
    });

    it('is closed without a word by Cancel while nothing was changed, and asks first once something was', async () => {
      const ref = await open(supplier([ACME_APPROVAL]));

      buttonByName(dialog(), 'Cancel').click();
      expect(await lastValueFrom(ref.closed, { defaultValue: undefined })).toBeUndefined();

      await open(supplier([ACME_APPROVAL]));
      await chooseOption(dialog(), 'Add what it is approved for', 'Local manufacture');
      await vi.waitFor(() => expect(rows()).toHaveLength(2));
      buttonByName(dialog(), 'Cancel').click();

      await vi.waitFor(() => expect(document.querySelector('[role="alertdialog"]')).not.toBeNull());
      expect(textOf(document.querySelector('[role="alertdialog"]') as Element)).toContain('Discard changes?');
    });
  });

  describe('when the manufacturers cannot be had', () => {
    it('says so in the server\'s own words above the box, offers to try again, and still offers local manufacture', async () => {
      manufacturersOfSupplier.mockReturnValueOnce(refusal(404, { code: 'supplier.not_found', detail: 'There is no supplier like that, or you may not see it.' }));
      await open();

      await vi.waitFor(() => expect(textOf(dialog())).toContain('The manufacturers this supplier deals in could not be loaded'));
      expect(textOf(dialog())).toContain('There is no supplier like that, or you may not see it.');
      expect(await offered()).toEqual(['Local manufacture']);

      manufacturersOfSupplier.mockReturnValue(of([ACME]));
      buttonByName(dialog(), 'Try again').click();

      await vi.waitFor(() => expect(textOf(dialog())).not.toContain('could not be loaded'));
      expect(await offered()).toEqual(['Local manufacture', '29010420 · Acme Fasteners']);
      expect(manufacturersOfSupplier).toHaveBeenCalledTimes(2);
    });

    it('does not stop what is approved already from being kept', async () => {
      manufacturersOfSupplier.mockReturnValue(refusal(500, { code: 'server.error', detail: 'Failed.' }));
      const ref = await open(supplier([ACME_APPROVAL]));
      await vi.waitFor(() => expect(textOf(dialog())).toContain('could not be loaded'));

      buttonByName(dialog(), 'Save').click();

      expect(await lastValueFrom(ref.closed)).toEqual([ACME_APPROVAL]);
    });
  });

  describe('accessibility', () => {
    it('has no violations with what is approved, and with the box open', async () => {
      await open(supplier([ACME_APPROVAL, LOCAL_APPROVAL]));
      await expectNoAxeViolations(dialog());
    });

    it('has no violations with nothing approved', async () => {
      await open();
      await expectNoAxeViolations(dialog());
    });

    it('has no violations when the manufacturers could not be had', async () => {
      manufacturersOfSupplier.mockReturnValue(refusal(500, { code: 'server.error', detail: 'Failed.' }));
      await open(supplier([ACME_APPROVAL]));
      await vi.waitFor(() => expect(textOf(dialog())).toContain('could not be loaded'));

      await expectNoAxeViolations(dialog());
    });
  });
});
