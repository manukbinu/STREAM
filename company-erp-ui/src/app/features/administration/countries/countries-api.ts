import { Service } from '@angular/core';
import { RecordsApi } from '../data/records-api';
import type { Country, CountryInput } from './country-models';

@Service()
export class CountriesApi extends RecordsApi<Country, Country, CountryInput> {
  constructor() {
    super('countries');
  }
}
