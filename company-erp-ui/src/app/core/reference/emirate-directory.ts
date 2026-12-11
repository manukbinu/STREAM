import { httpResource } from '@angular/common/http';
import { Service, computed } from '@angular/core';
import type { SelectOption } from '@erp/ui';
import { API_PREFIX } from '../http/api-paths';

interface Emirate {
  readonly code: string;
  readonly name: string;
}

/** The seven emirates (`GET /api/v1/administration/emirates/options`), for the dropdown shown when a country is the United Arab Emirates. */
@Service()
export class EmirateDirectory {
  private readonly resource = httpResource<readonly Emirate[]>(() => `${API_PREFIX}/administration/emirates/options`);
  private readonly emirates = computed<readonly Emirate[]>(() => (this.resource.hasValue() ? this.resource.value() : []));

  readonly options = computed<readonly SelectOption<string>[]>(() => this.emirates().map((emirate) => ({ value: emirate.code, label: emirate.name })));

  /** The name of an emirate for a view; the code itself while the name is not known. */
  nameOf(code: string | null | undefined): string {
    return code ? (this.emirates().find((emirate) => emirate.code === code)?.name ?? code) : '';
  }
}
