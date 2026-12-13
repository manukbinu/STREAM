import { HttpParams } from '@angular/common/http';
import { Service } from '@angular/core';
import { API_PREFIX } from '@erp/core';
import { RecordsApi } from '@erp/core/records';
import { map, type Observable } from 'rxjs';
import type { DocumentTypeChoice, StoredFile, TermsText } from '../record-parts/record-rows';
import type { SupplierDetail, SupplierDuplicate, SupplierInput, SupplierSummary, SupplyChoice } from './supplier-models';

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

  paymentSchedules(): Observable<readonly ScheduleChoice[]> {
    return this.http.get<readonly ScheduleChoice[]>(`${API_PREFIX}/operations/payment-schedules/options`);
  }

  /** The manufacturers a supplier can be said to deal in. */
  manufacturers(): Observable<readonly SupplyChoice[]> {
    return this.http.get<readonly SupplyChoice[]>(`${API_PREFIX}/procurement/manufacturers/options`);
  }

  /** The item categories a supplier can be said to deal in. */
  itemCategories(): Observable<readonly SupplyChoice[]> {
    return this.http.get<readonly SupplyChoice[]>(`${API_PREFIX}/procurement/item-categories/options`);
  }

  /** The terms that can apply to a supplier, with their wording. */
  terms(): Observable<readonly TermsText[]> {
    return this.http.get<readonly TermsText[]>(`${API_PREFIX}/operations/terms-and-conditions/options`, { params: { for: 'supplier' } });
  }
}
