import { httpResource } from '@angular/common/http';
import { Service, computed } from '@angular/core';
import type { SelectOption } from '@erp/ui';
import { API_PREFIX } from '../http/api-paths';

/** A country as `GET /api/v1/administration/countries/options` sends it. One that is inactive or deleted names records, but is not offered. */
export interface CountryOption {
  readonly code: string;
  readonly name: string;
  readonly isActive: boolean;
  readonly currencyCode?: string | null;
}

/**
 * The countries an administrator keeps (Administration, Country): the one list every country dropdown and every country name in the
 * application comes from. Every screen that shows a country asks here and never has a list of its own.
 */
@Service()
export class CountryDirectory {
  private readonly resource = httpResource<readonly CountryOption[]>(() => `${API_PREFIX}/administration/countries/options`);

  private readonly countries = computed<readonly CountryOption[]>(() => (this.resource.hasValue() ? this.resource.value() : []));
  private readonly names = computed(() => new Map(this.countries().map((country) => [country.code, country.name])));

  /** What a dropdown offers: the active countries, and the one the record already has even if it is no longer active. */
  options(current: string | null = null): readonly SelectOption<string>[] {
    return this.countries()
      .filter((country) => country.isActive || country.code === current)
      .map((country) => ({ value: country.code, label: country.name, description: country.code }));
  }

  /** The name of a country for a list or a view; the code itself while the name is not known. */
  nameOf(code: string | null | undefined): string {
    return code ? (this.names().get(code) ?? code) : '';
  }

  /** The currency of a country (ISO 4217), or an empty string when it has none or the country is not known. */
  currencyOf(code: string | null | undefined): string {
    return this.countries().find((country) => country.code === code)?.currencyCode ?? '';
  }

  /** The currencies of the active countries, each once, for a dropdown; the one already chosen stays offered. */
  currencies(current: string | null = null): readonly SelectOption<string>[] {
    const codes = new Set(this.countries().filter((country) => country.isActive).map((country) => country.currencyCode ?? ''));
    codes.add(current ?? '');
    codes.delete('');
    return [...codes].sort().map((code) => ({ value: code, label: code }));
  }

  /** Asks the server again: a screen that shows countries is opening, or one was just changed. */
  reload(): void {
    this.resource.reload();
  }
}
