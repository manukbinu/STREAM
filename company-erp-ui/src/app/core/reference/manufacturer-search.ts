import { HttpClient, HttpParams } from '@angular/common/http';
import { Service, inject } from '@angular/core';
import type { LookupOption, SelectOption } from '@erp/ui';
import { forkJoin, map, of, type Observable } from 'rxjs';
import { API_PREFIX } from '../http/api-paths';

/**
 * A manufacturer as `GET /api/v1/procurement/manufacturers/options` sends it. A manufacturer is a supplier whose supplier category is Manufacturer: the endpoint answers only
 * such suppliers (whichever branch keeps the record), and `id` is the supplier's own id.
 */
export interface ManufacturerChoice {
  readonly id: number;
  /**
   * Its ID: the supplier's ID, which is usually the customer's own number for it. A manufacturer always has one now; a choice that somehow has none is still named by its name
   * alone.
   */
  readonly code: string | null;
  readonly name: string;
  readonly countryCode: string | null;
}

/**
 * How a manufacturer is named to a person everywhere: "29010420 · NORTHWIND CONTROLS CORP.", or its name alone when it has no ID. The server writes the same label
 * wherever it names a manufacturer in one string, so what a record says and what a search offers read alike. Two manufacturers may go by one name, which is what the ID in
 * front is for. (Where people work with items, every other supplier is shown by its ID alone. RFQs and supplier quotations name each supplier in this same way, `docs/adr/0068`.)
 */
export const manufacturerLabel = (manufacturer: { readonly code?: string | null; readonly name: string }): string =>
  manufacturer.code ? `${manufacturer.code} · ${manufacturer.name}` : manufacturer.name;

/** What a list of choices (`erp-select`, `erp-multi-select`) offers for a manufacturer: its label, with the code of its country under it. */
export function manufacturerSelectOption(choice: ManufacturerChoice): SelectOption<number> {
  return choice.countryCode ? { value: choice.id, label: manufacturerLabel(choice), description: choice.countryCode } : { value: choice.id, label: manufacturerLabel(choice) };
}

/** What a lookup (`erp-lookup`) offers for a manufacturer: the same as a list's. */
export function manufacturerLookupOption(choice: ManufacturerChoice): LookupOption<number> {
  return manufacturerSelectOption(choice);
}

/** How many manufacturers one search answers: the most the server gives. A person types more to narrow it. */
export const MANUFACTURERS_AT_A_TIME = 50;

/** How many ids one question names. The server takes a hundred; fifty also keeps each answer well inside what it sends at once. */
const IDS_AT_A_TIME = 50;

/**
 * The one way every screen finds a manufacturer, that is a supplier of the Manufacturer category. A company has thousands of them, so no screen loads the list: it asks the
 * server for the ones that go with what was typed (`search`), or for the ones it already holds by their ids (`byIds`, which also answers for a manufacturer that has been
 * switched off, so that a record that names one can still say who it is). It never answers for a supplier of another category, whatever ids it is asked for. The three that
 * follow are the same two questions in the shape the controls take, so that a screen gives its control one of them and nothing more.
 *
 * It is here, in the core, because Items, Suppliers and RFQs all pick a manufacturer and a feature never reaches into another.
 */
@Service()
export class ManufacturerSearch {
  private readonly http = inject(HttpClient);
  private readonly url = `${API_PREFIX}/procurement/manufacturers/options`;

  /** The active manufacturers whose ID, name or other name contains `term` (all of them, first by name, when it is empty), at most `take`. */
  search(term: string, take = MANUFACTURERS_AT_A_TIME): Observable<readonly ManufacturerChoice[]> {
    let params = new HttpParams().set('take', take);
    const text = term.trim();
    if (text !== '') {
      params = params.set('search', text);
    }
    return this.http.get<readonly ManufacturerChoice[]>(this.url, { params });
  }

  /** The manufacturers with these ids, whatever their status: what a record that names them needs to say who they are. Nothing is asked when there are none. */
  byIds(ids: readonly number[]): Observable<readonly ManufacturerChoice[]> {
    const wanted = [...new Set(ids)];
    if (wanted.length === 0) {
      return of([]);
    }

    const asks: Observable<readonly ManufacturerChoice[]>[] = [];
    for (let start = 0; start < wanted.length; start += IDS_AT_A_TIME) {
      const params = new HttpParams().set('ids', wanted.slice(start, start + IDS_AT_A_TIME).join(','));
      asks.push(this.http.get<readonly ManufacturerChoice[]>(this.url, { params }));
    }
    return forkJoin(asks).pipe(map((answers) => answers.flat()));
  }

  /** For `erp-lookup`'s `[search]`: what the server finds for what was typed. */
  readonly lookupSearch = (term: string): Observable<readonly LookupOption<number>[]> => this.search(term).pipe(map((found) => found.map(manufacturerLookupOption)));

  /** For `erp-lookup`'s `[resolve]`: the label of the manufacturer a form already holds; none when the server does not know it. */
  readonly lookupResolve = (id: number): Observable<LookupOption<number> | null> =>
    this.byIds([id]).pipe(map((found) => (found.length === 0 ? null : manufacturerLookupOption(found[0]))));

  /** For `erp-multi-select`'s `[search]`: what the server finds for what was typed, as the options of a list. */
  readonly selectSearch = (term: string): Observable<readonly SelectOption<number>[]> => this.search(term).pipe(map((found) => found.map(manufacturerSelectOption)));
}
