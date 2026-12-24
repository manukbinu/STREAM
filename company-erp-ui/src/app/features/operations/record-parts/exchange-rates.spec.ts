import { comparisonRate } from '../../../../testing/comparison';
import { RATE_MESSAGES, RateFields, parseRate, rateOrigin, rateText, rateWords } from './exchange-rates';

describe('an exchange rate in words', () => {
  it('says where it is from', () => {
    expect(rateOrigin(comparisonRate())).toBe('rate of 22 Dec 2026');
    expect(rateOrigin(comparisonRate({ byHand: true, asOf: null }))).toBe('typed');
    expect(rateOrigin(comparisonRate({ asOf: null }))).toBeNull();
  });

  it('is one line for a record that is only looked at, and nothing when nobody knows it', () => {
    expect(rateWords(comparisonRate(), 'USD')).toBe('1 EUR = 1.0859 USD, rate of 22 Dec 2026');
    expect(rateWords(comparisonRate({ byHand: true, asOf: null, rate: 0.0000082 }), 'USD')).toBe('1 EUR = 0.0000082 USD, typed');
    expect(rateWords(comparisonRate({ rate: null }), 'USD')).toBeNull();
  });

  it('is written in plain digits, whatever its size', () => {
    expect([1.0859, 0.0000082, 25340.5].map(rateText)).toEqual(['1.0859', '0.0000082', '25340.5']);
  });

  it('is read as a person types it, and never guessed', () => {
    expect([' 1.0859 ', '0.000000000001', '1000000000'].map(parseRate)).toEqual([1.0859, 0.000000000001, 1000000000]);
    for (const typed of ['', '0', '-1', '1,0859', '1.', '.5', '1e3', 'abc', '1.0000000000001', '1000000001']) {
      expect(parseRate(typed), typed).toBeNull();
    }
    expect(RATE_MESSAGES['exchangeRate'](true, { label: '' })).toBe('Enter a rate above zero, such as 1.0859.');
  });
});

describe('RateFields', () => {
  /** The fields of a record that needs a rate for euros and one for yen. */
  function fields(euro = comparisonRate(), yen = comparisonRate({ currency: 'JPY', rate: 0.0062, todays: 0.0063 })) {
    const made = new RateFields();
    made.follow([euro, yen]);
    return { made, text: (currency: string) => made.record.controls[currency].controls.text };
  }

  it('has a field for each currency that needs one, which holds the rate that is used, and nothing is sent of it', () => {
    const { made, text } = fields();

    expect([text('EUR').value, text('JPY').value]).toEqual(['1.0859', '0.0062']);
    expect(made.sources()).toEqual({ EUR: 'kept', JPY: 'kept' });
    expect(made.input()).toEqual([]);
  });

  it('sends what is typed, and asks for the day\'s when a field is emptied', () => {
    const { made, text } = fields();
    text('EUR').setValue('1.1');
    text('JPY').setValue(' ');

    expect(made.sources()).toEqual({ EUR: 'typed', JPY: 'today' });
    expect(made.input()).toEqual([
      { currency: 'EUR', rate: 1.1 },
      { currency: 'JPY', rate: null },
    ]);
  });

  it('follows the rates that were used, but for one that somebody typed, and forgets a currency that is not needed any more', () => {
    const { made, text } = fields();
    text('EUR').setValue('1.1');

    made.follow([comparisonRate({ rate: 1.1, byHand: true }), comparisonRate({ currency: 'JPY', rate: 0.0064 }), comparisonRate({ currency: 'GBP', rate: null })]);
    expect([text('EUR').value, text('JPY').value, text('GBP').value]).toEqual(['1.1', '0.0064', '']);

    made.follow([comparisonRate({ currency: 'GBP', rate: 1.27 })]);
    expect(Object.keys(made.record.controls)).toEqual(['GBP']);
    expect(text('GBP').value).toBe('1.27');
  });

  it('takes the day\'s for every currency the source knows, and says when it knows none', () => {
    const { made, text } = fields(comparisonRate({ todays: 1.0902 }), comparisonRate({ currency: 'JPY', rate: 0.0062, todays: null }));

    expect(made.useTodays([comparisonRate({ todays: 1.0902 }), comparisonRate({ currency: 'JPY', todays: null })])).toBe(true);
    expect([text('EUR').value, text('JPY').value]).toEqual(['1.0902', '0.0062']);
    expect(made.sources()).toEqual({ EUR: 'today', JPY: 'kept' });
    expect(made.record.dirty).toBe(true);
    expect(made.useTodays([comparisonRate({ todays: null })])).toBe(false);
  });

  it('starts over with another currency of the record, or with the record read again', () => {
    const { made, text } = fields();
    text('EUR').setValue('1.1');

    made.forget();
    expect(made.input()).toEqual([]);
    made.follow([comparisonRate({ rate: 3.9 })]);
    expect(text('EUR').value).toBe('3.9');

    made.clear();
    expect(Object.keys(made.record.controls)).toEqual([]);
  });

  it('says which rate cannot be read', () => {
    const { made, text } = fields();
    text('EUR').setValue('about one');

    expect(text('EUR').errors).toEqual({ exchangeRate: true });
    expect(made.record.valid).toBe(false);
  });
});
