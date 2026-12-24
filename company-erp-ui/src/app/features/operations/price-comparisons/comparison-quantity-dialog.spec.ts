import { TestBed } from '@angular/core/testing';
import { ApiError } from '@erp/core';
import { ModalService } from '@erp/ui';
import { of, throwError } from 'rxjs';
import { afterEach, beforeEach, vi } from 'vitest';
import { expectNoAxeViolations } from '../../../../testing/axe';
import { gasket } from '../../../../testing/comparison';
import { buttonByName, fieldByLabel, textOf, typeInto } from '../../../../testing/dom';
import { chooseOption } from '../../../../testing/financial';
import { wordsUnder } from '../../../../testing/item-lines';
import { RfqsApi } from '../rfqs/rfqs-api';
import type { ComparisonItem } from './comparison-models';
import { ComparisonQuantityDialog, type ComparisonQuantity, type ComparisonQuantityData } from './comparison-quantity-dialog';

describe('ComparisonQuantityDialog', () => {
  const units = vi.fn<RfqsApi['units']>();

  beforeEach(() => {
    units.mockReset().mockReturnValue(
      of([
        { id: 7, code: 'EA', name: 'Each' },
        { id: 8, code: 'M', name: 'Metre' },
      ]),
    );
    TestBed.configureTestingModule({ providers: [{ provide: RfqsApi, useValue: { units } }] });
  });

  afterEach(() => TestBed.inject(ModalService).closeAll());

  const dialog = () => document.querySelector('[role="dialog"]') as HTMLElement;
  const quantity = () => fieldByLabel(dialog(), 'Quantity') as HTMLInputElement;

  async function open(item: ComparisonItem = gasket()) {
    const ref = TestBed.inject(ModalService).open<ComparisonQuantityDialog, ComparisonQuantity, ComparisonQuantityData>(ComparisonQuantityDialog, { title: 'Quantity of item 1', mode: 'edit', size: 'md', data: { item } });
    const closed = vi.fn();
    ref.closed.subscribe(closed);
    await vi.waitFor(() => expect(dialog()?.querySelector('form')).toBeInstanceOf(HTMLFormElement));
    return closed;
  }

  it('starts from what the item has, and closes with the quantity and the unit for the table', async () => {
    const closed = await open();
    expect(textOf(dialog())).toContain('Spiral gasket');
    expect(quantity().value).toBe('10');
    await expectNoAxeViolations(dialog());

    typeInto(quantity(), '12.5');
    await chooseOption(dialog(), 'Unit', 'Metre');
    buttonByName(dialog(), 'Put in the table').click();

    await vi.waitFor(() => expect(closed).toHaveBeenCalledWith({ quantity: 12.5, unitId: 8 }));
  });

  it('does not close with a quantity that cannot be one', async () => {
    const closed = await open();

    for (const typed of ['', '0', 'ten']) {
      typeInto(quantity(), typed);
      buttonByName(dialog(), 'Put in the table').click();
      await vi.waitFor(() => expect(quantity().getAttribute('aria-invalid')).toBe('true'));
      expect(wordsUnder(quantity())).not.toBe('');
    }
    expect(closed).not.toHaveBeenCalled();
  });

  it('keeps a unit that is no longer offered', async () => {
    const closed = await open(gasket({ unitId: 99, unitCode: 'KEG' }));
    expect(textOf(dialog())).toContain('KEG');

    typeInto(quantity(), '11');
    buttonByName(dialog(), 'Put in the table').click();

    await vi.waitFor(() => expect(closed).toHaveBeenCalledWith({ quantity: 11, unitId: 99 }));
  });

  it('says that the units could not be loaded, and still takes another quantity', async () => {
    units.mockReturnValue(throwError(() => new ApiError(503, 'service.unavailable', 'The service is not available.')));
    const closed = await open();
    expect(textOf(dialog())).toContain('The units could not be loaded.');

    typeInto(quantity(), '11');
    buttonByName(dialog(), 'Put in the table').click();

    await vi.waitFor(() => expect(closed).toHaveBeenCalledWith({ quantity: 11, unitId: 7 }));
  });
});
