import { HttpParams } from '@angular/common/http';
import { Service } from '@angular/core';
import { API_PREFIX } from '@erp/core';
import { RecordsApi } from '@erp/core/records';
import { map, type Observable } from 'rxjs';
import type { DocumentTypeChoice, StoredFile, TermsText } from '../record-parts/record-rows';
import type { ItemChoice, LeftOutVendors, SupplierDetail, SupplierDuplicate, SupplierImportResult, SupplierInput, SupplierSummary, SupplyChoice } from './supplier-models';

/** How many items one search shows: the person types more to narrow it. */
const ITEMS_AT_A_TIME = 50;

/** A supplier category as a dropdown needs it. `isManufacturer` says it is the Manufacturer category, which is what makes a supplier a manufacturer. */
export interface CategoryChoice {
  readonly id: number;
  readonly code: string;
  readonly name: string;
  readonly isManufacturer: boolean;
}

export interface ScheduleChoice {
  readonly id: number;
  readonly name: string;
}

/** The suppliers of the company the person is working in, and the choices their form offers. */
@Service()
export class SuppliersApi extends RecordsApi<SupplierSummary, SupplierDetail, SupplierInput> {
  constructor() {
    super('suppliers', 'operations');
  }

  /** Switching a supplier off takes a reason, which is kept with it. */
  deactivateFor(id: number, reason: string): Observable<SupplierDetail> {
    return this.http.post<SupplierDetail>(`${this.base}/${id}/deactivate`, { reason });
  }

  /** The ID to propose for a new supplier; null when there is none to follow yet. */
  nextCode(): Observable<string | null> {
    return this.http.get<{ readonly code: string | null }>(`${this.base}/next-code`).pipe(map((next) => next.code ?? null));
  }

  /** The other suppliers that have this TRN or this trade licence number. */
  duplicates(taxNumber: string, tradeLicenceNumber: string, exceptId: number | null): Observable<readonly SupplierDuplicate[]> {
    let params = new HttpParams();
    if (taxNumber) {
      params = params.set('taxNumber', taxNumber);
    }
    if (tradeLicenceNumber) {
      params = params.set('tradeLicenceNumber', tradeLicenceNumber);
    }
    if (exceptId !== null) {
      params = params.set('exceptId', exceptId);
    }
    return this.http.get<readonly SupplierDuplicate[]>(`${this.base}/duplicates`, { params });
  }

  /** Sends a file ahead of the supplier's own Save, which then names it by the id this answers with. */
  upload(purpose: 'picture' | 'document', file: File): Observable<StoredFile> {
    const form = new FormData();
    form.append('purpose', purpose);
    form.append('file', file);
    return this.http.post<StoredFile>(`${API_PREFIX}/operations/supplier-files`, form);
  }

  pictureUrl(supplierId: number): string {
    return `${this.base}/${supplierId}/picture`;
  }

  documentFileUrl(supplierId: number, documentId: number): string {
    return `${this.base}/${supplierId}/documents/${documentId}/file`;
  }

  documentTypes(): Observable<readonly DocumentTypeChoice[]> {
    return this.http.get<readonly DocumentTypeChoice[]>(`${API_PREFIX}/operations/document-types/options`);
  }

  /** The supplier categories a supplier can be of: the company's active ones, each saying whether it is the Manufacturer category. */
  supplierCategories(): Observable<readonly CategoryChoice[]> {
    return this.http.get<readonly CategoryChoice[]>(`${API_PREFIX}/operations/supplier-categories/options`);
  }

  paymentSchedules(): Observable<readonly ScheduleChoice[]> {
    return this.http.get<readonly ScheduleChoice[]>(`${API_PREFIX}/operations/payment-schedules/options`);
  }

  /** The main groups and sub groups a supplier can be said to deal in, each named by its number and description. The third level of the product groups is the items themselves. */
  productGroups(): Observable<readonly SupplyChoice[]> {
    return this.http
      .get<
        readonly { readonly id: number; readonly number: string; readonly description: string }[]
      >(`${API_PREFIX}/procurement/product-groups/options`)
      .pipe(
        map((groups) =>
          groups.map((group) => ({ id: group.id, name: `${group.number} — ${group.description}` })),
        ),
      );
  }

  /** The active items that go with what was typed (an ID, a name, a part number or a customer's part number): the ones a supplier can be named for. */
  findItems(search: string, take = ITEMS_AT_A_TIME): Observable<readonly ItemChoice[]> {
    let params = new HttpParams().set('take', take);
    const text = search.trim();
    if (text !== '') {
      params = params.set('search', text);
    }
    return this.http.get<readonly ItemChoice[]>(`${API_PREFIX}/procurement/items/options`, { params });
  }

  /** Reads an Excel approved vendor list and says what importing it would do, leaving out the vendors in `leaveOut`. Nothing is saved. */
  checkImport(file: File, leaveOut: string): Observable<SupplierImportResult> {
    return this.send(file, leaveOut, false);
  }

  /**
   * Reads an Excel approved vendor list and saves it, leaving out the vendors in `leaveOut` (which the server remembers for next time): the suppliers, manufacturers (suppliers of the
   * Manufacturer category) and items it names that the company lacks are added, and so is what links them. Nothing the company has is changed, switched on or off, or deleted.
   */
  import(file: File, leaveOut: string): Observable<SupplierImportResult> {
    return this.send(file, leaveOut, true);
  }

  /** The vendor numbers the company left out the last time, which the import window offers again. */
  leftOut(): Observable<readonly string[]> {
    return this.http.get<LeftOutVendors>(`${this.base}/import/left-out`).pipe(map((left) => left.vendors));
  }

  private send(file: File, leaveOut: string, commit: boolean): Observable<SupplierImportResult> {
    const form = new FormData();
    form.append('file', file);
    form.append('leaveOut', leaveOut);
    return this.http.post<SupplierImportResult>(`${this.base}/import`, form, { params: { commit } });
  }

  /** The terms that can apply to a supplier, with their wording. */
  terms(): Observable<readonly TermsText[]> {
    return this.http.get<readonly TermsText[]>(`${API_PREFIX}/operations/terms-and-conditions/options`, { params: { for: 'supplier' } });
  }
}
