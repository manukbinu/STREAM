import { formatText } from './format';

describe('formatText', () => {
  it('puts each value where its name is', () => {
    expect(formatText('Remove {label}', { label: 'Administrator' })).toBe('Remove Administrator');
    expect(formatText('{count} of {total}', { count: 3, total: 10 })).toBe('3 of 10');
  });

  it('puts a value in as many places as it is named', () => {
    expect(formatText('{x} and {x}', { x: 'a' })).toBe('a and a');
  });

  it('leaves a part with no value as it was written, so that a missing value shows', () => {
    expect(formatText('Remove {label}', {})).toBe('Remove {label}');
  });

  it('does not take a name from the prototype, nor interpret what a value contains', () => {
    expect(formatText('{toString}', {})).toBe('{toString}');
    expect(formatText('Remove {label}', { label: '{count}' })).toBe('Remove {count}');
    expect(formatText('{a}', { a: '$&' })).toBe('$&');
  });

  it('leaves a text without parts alone', () => {
    expect(formatText('Select all', { count: 1 })).toBe('Select all');
  });
});
