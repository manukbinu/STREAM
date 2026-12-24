import { TestBed } from '@angular/core/testing';
import { ApiError } from '@erp/core';
import { Subject } from 'rxjs';
import { beforeEach, vi } from 'vitest';
import { SHIPPING } from '../../../../testing/cost-sheet';
import type { ChargeTypeChoice } from '../charge-types/charge-type-models';
import { ChargeTypesApi } from '../charge-types/charge-types-api';
import { injectChargeTypes } from './charge-type-choices';

describe('injectChargeTypes', () => {
  let answer: Subject<readonly ChargeTypeChoice[]>;
  const choices = vi.fn<ChargeTypesApi['choices']>();

  beforeEach(() => {
    answer = new Subject();
    choices.mockReset().mockImplementation(() => answer.asObservable());
    TestBed.configureTestingModule({ providers: [{ provide: ChargeTypesApi, useValue: { choices } }] });
  });

  it('has the types on offer once they are there, asked for once', () => {
    const offered = TestBed.runInInjectionContext(() => injectChargeTypes());
    expect(offered()).toBeUndefined();

    answer.next([SHIPPING]);

    expect(offered()).toEqual({ types: [SHIPPING], failed: false });
    expect(choices).toHaveBeenCalledOnce();
  });

  it('says that they could not be read, and has none then', () => {
    const offered = TestBed.runInInjectionContext(() => injectChargeTypes());

    answer.error(new ApiError(503, 'service.unavailable', 'The service is not available.'));

    expect(offered()).toEqual({ types: [], failed: true });
  });
});
