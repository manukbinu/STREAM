import { FormArray } from '@angular/forms';
import { HANDLING, SHIPPING } from '../../../../testing/cost-sheet';
import { CHARGE_MESSAGES, chargeLine, chargesOf, lineOfCharge, type ChargeLine } from './charge-lines';

const DOLLARS = 'USD';

/** What is wrong with a line, by the box it is wrong with. */
const wrongWith = (line: ChargeLine) => Object.fromEntries(Object.entries(line.controls).flatMap(([name, control]) => (control.errors === null ? [] : [[name, Object.keys(control.errors)[0]]])));

describe('a charge that is filled in', () => {
  it('starts with the currency of the cost sheet, as an amount, and is not wrong while nothing is put in', () => {
    const line = chargeLine({ currency: DOLLARS });

    expect(line.getRawValue()).toEqual({ chargeTypeId: null, description: '', basis: 'amount', value: '', currency: 'USD' });
    expect(line.valid).toBe(true);
  });

  it('asks for the rest of it as soon as anything is put in, whatever that is', () => {
    const byType = chargeLine({ currency: DOLLARS });
    byType.controls.chargeTypeId.setValue(SHIPPING.id);
    expect(wrongWith(byType)).toEqual({ value: 'chargeAmountNeeded' });

    const byAmount = chargeLine({ currency: DOLLARS });
    byAmount.controls.value.setValue('243');
    expect(wrongWith(byAmount)).toEqual({ chargeTypeId: 'chargeType' });

    const byDescription = chargeLine({ currency: DOLLARS });
    byDescription.controls.description.setValue('Sea freight');
    expect(wrongWith(byDescription)).toEqual({ chargeTypeId: 'chargeType', value: 'chargeAmountNeeded' });

    byDescription.controls.description.setValue('');
    expect(byDescription.valid).toBe(true);
  });

  it('asks for a percentage when it is one, for which no currency is needed, and keeps the currency for when it is an amount again', () => {
    const line = chargeLine({ chargeTypeId: SHIPPING.id, value: '243', currency: '' });
    expect(wrongWith(line)).toEqual({ currency: 'currency' });

    line.controls.currency.setValue('eur');
    line.controls.basis.setValue('percentage');
    expect(line.valid).toBe(true);
    line.controls.value.setValue('1200');
    expect(wrongWith(line)).toEqual({ value: 'percentage' });
    line.controls.value.setValue('');
    expect(wrongWith(line)).toEqual({ value: 'percentageNeeded' });

    line.controls.basis.setValue('amount');
    expect(line.controls.currency.value).toBe('EUR');
    expect(wrongWith(line)).toEqual({ value: 'chargeAmountNeeded' });
  });

  it('says what is wrong in words that can be acted on', () => {
    const words = (key: string) => CHARGE_MESSAGES[key](true, { label: '' });

    expect(words('chargeAmount')).toBe('Enter an amount such as 1250.50.');
    expect(words('percentage')).toBe('Enter a percentage from 0 to 1000, such as 7.5.');
    expect(words('currency')).toBe('Three letters, such as USD.');
    // A select says the words that come with the error.
    const line = chargeLine({ value: '5', currency: DOLLARS });
    expect(line.controls.chargeTypeId.errors).toEqual({ chargeType: 'Choose the type.' });
  });

  it('keeps what the server said of a box while another one is typed in', () => {
    const line = chargeLine({ chargeTypeId: SHIPPING.id, value: '243', currency: DOLLARS });
    line.controls.value.setErrors({ server: 'USD has two decimals.' });

    line.controls.description.setValue('Sea freight');

    expect(line.controls.value.errors).toEqual({ server: 'USD has two decimals.' });
  });

  it('holds a charge that is there already, as it would be typed', () => {
    expect(lineOfCharge({ chargeTypeId: SHIPPING.id, description: null, basis: 'amount', value: 1250.5, currency: 'EUR' }, DOLLARS).getRawValue()).toEqual({
      chargeTypeId: SHIPPING.id,
      description: '',
      basis: 'amount',
      value: '1250.5',
      currency: 'EUR',
    });
    // A percentage has no currency: the one of the sheet stands ready for when it becomes an amount.
    expect(lineOfCharge({ chargeTypeId: SHIPPING.id, description: 'All in', basis: 'percentage', value: 7.5, currency: null }, DOLLARS).getRawValue()).toMatchObject({ value: '7.5', currency: 'USD' });
  });
});

describe('what the lines come to', () => {
  const lines = (...all: ChargeLine[]) => new FormArray<ChargeLine>(all);

  it('is a charge for each, trimmed and in capitals, a percentage without a currency', () => {
    const { inputs } = chargesOf(
      lines(
        chargeLine({ chargeTypeId: SHIPPING.id, description: '  Sea freight ', value: ' 1,250.50 ', currency: 'eur' }),
        chargeLine({ chargeTypeId: HANDLING.id, basis: 'percentage', value: '7.5%', currency: DOLLARS }),
      ),
    );

    expect(inputs).toEqual([
      { chargeTypeId: SHIPPING.id, description: 'Sea freight', basis: 'amount', value: 1250.5, currency: 'EUR' },
      { chargeTypeId: HANDLING.id, description: null, basis: 'percentage', value: 7.5, currency: null },
    ]);
  });

  it('leaves out a line that is empty or still being filled in, and says which lines count', () => {
    const empty = chargeLine({ currency: DOLLARS });
    const halfway = chargeLine({ chargeTypeId: SHIPPING.id, currency: DOLLARS });
    const unreadable = chargeLine({ chargeTypeId: SHIPPING.id, value: '12,5', currency: DOLLARS });
    const noCurrency = chargeLine({ chargeTypeId: SHIPPING.id, value: '12', currency: 'US' });
    const whole = chargeLine({ chargeTypeId: SHIPPING.id, value: '0', currency: DOLLARS });

    const sent = chargesOf(lines(empty, halfway, unreadable, noCurrency, whole));

    expect(sent.inputs).toEqual([{ chargeTypeId: SHIPPING.id, description: null, basis: 'amount', value: 0, currency: 'USD' }]);
    expect(sent.lines).toEqual([whole]);
  });
});
