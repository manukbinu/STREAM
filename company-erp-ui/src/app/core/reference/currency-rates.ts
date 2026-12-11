import { httpResource } from '@angular/common/http';
import { Service, computed } from '@angular/core';
import { API_PREFIX } from '../http/api-paths';

/** What `GET /api/v1/administration/countries/rates` sends: what one unit of each currency is worth in AED. */
interface CurrencyRatesResponse {
  readonly asOf: string | null;
  readonly rates: Readonly<Record<string, number>>;
}

/** A rate of 1 or more reads with four decimals; a smaller one keeps four significant digits, so it never reads as zero. */
const LARGE = new Intl.NumberFormat('en', { minimumFractionDigits: 4, maximumFractionDigits: 4 });
const SMALL = new Intl.NumberFormat('en', { maximumSignificantDigits: 4 });

/** The current rates, as the countries screen and a customer show them. */
@Service()
export class CurrencyRates {
  private readonly resource = httpResource<CurrencyRatesResponse>(() => `${API_PREFIX}/administration/countries/rates`);
  private readonly rates = computed(() => (this.resource.hasValue() ? this.resource.value().rates : {}));

  /** "3.6725 AED" for a currency code; empty when there is no code or no rate for it. */
  inAed(currencyCode: string | null | undefined): string {
    const code = currencyCode?.trim().toUpperCase() ?? '';
    const rate = Object.hasOwn(this.rates(), code) ? this.rates()[code] : undefined;
    return rate === undefined ? '' : `${(rate >= 1 ? LARGE : SMALL).format(rate)} AED`;
  }

  /** Asks the server again: a screen that shows rates is opening. */
  reload(): void {
    this.resource.reload();
  }
}
