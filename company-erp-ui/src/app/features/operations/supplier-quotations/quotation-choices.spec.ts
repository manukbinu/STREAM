import { TestBed } from '@angular/core/testing';
import { firstValueFrom, of } from 'rxjs';
import { vi } from 'vitest';
import { QuotationChoices } from './quotation-choices';
import { QuotationsApi } from './quotations-api';

const asked = { id: 3, code: 'SED-S003', name: 'Example Supplies LLC', wasAsked: true, quotationId: null, quotationNumber: null };

describe('QuotationChoices', () => {
  const rfqChoices = vi.fn<QuotationsApi['rfqChoices']>();
  const supplierChoices = vi.fn<QuotationsApi['supplierChoices']>();
  const choices = () => TestBed.inject(QuotationChoices);

  beforeEach(() => {
    rfqChoices.mockReset().mockReturnValue(of([{ id: 7, number: 'RFQ-26-00001', title: 'Pumps', status: 'sent' }]));
    supplierChoices.mockReset().mockReturnValue(of([asked]));
    TestBed.configureTestingModule({ providers: [{ provide: QuotationsApi, useValue: { rfqChoices, supplierChoices } }] });
  });

  it('offers RFQs by number, with the title under it', async () => {
    expect(await firstValueFrom(choices().findRfqs('pum'))).toEqual([{ value: 7, label: 'RFQ-26-00001', description: 'Pumps' }]);
    expect(rfqChoices).toHaveBeenCalledWith({ search: 'pum' });
  });

  it('offers suppliers by ID and name, with what each has to do with the RFQ', async () => {
    supplierChoices.mockReturnValue(
      of([asked, { ...asked, id: 8, code: 'SED-S008', name: 'Sample Trading FZE', quotationId: 5, quotationNumber: 'SQ-26-00001' }, { ...asked, id: 9, code: 'SED-S009', name: 'Other LLC', wasAsked: false }]),
    );

    expect(await firstValueFrom(choices().findSuppliers('s', 7))).toEqual([
      { value: 3, label: 'SED-S003 · Example Supplies LLC', description: 'Was asked for this RFQ' },
      { value: 8, label: 'SED-S008 · Sample Trading FZE', description: 'Has quotation SQ-26-00001' },
      { value: 9, label: 'SED-S009 · Other LLC', description: undefined },
    ]);
    expect(supplierChoices).toHaveBeenCalledWith({ search: 's' }, 7);
  });

  it('names what is chosen already by its id, and says when there is no such thing any more', async () => {
    expect((await firstValueFrom(choices().rfqById(7)))?.label).toBe('RFQ-26-00001');
    expect((await firstValueFrom(choices().supplierById(3)))?.label).toBe('SED-S003 · Example Supplies LLC');
    expect(supplierChoices).toHaveBeenCalledWith({ ids: [3] });

    rfqChoices.mockReturnValue(of([]));
    supplierChoices.mockReturnValue(of([]));
    expect(await firstValueFrom(choices().rfqById(7))).toBeNull();
    expect(await firstValueFrom(choices().supplierById(3))).toBeNull();
  });
});
