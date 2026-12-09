import { TestBed } from '@angular/core/testing';
import { FormControl, Validators } from '@angular/forms';
import { DEFAULT_VALIDATION_MESSAGES, FALLBACK_MESSAGE_KEY, VALIDATION_MESSAGES, describeErrors, provideValidationMessages } from './validation-messages';

describe('validation messages', () => {
  const describeControl = (control: FormControl, label?: string) => describeErrors(control.errors, DEFAULT_VALIDATION_MESSAGES, { label });

  describe('the defaults', () => {
    it('say what is required, with the label when there is one', () => {
      const control = new FormControl('', Validators.required);

      expect(describeControl(control, 'Company name')).toEqual(['Company name is required.']);
      expect(describeControl(control)).toEqual(['This field is required.']);
    });

    it('cover the validators Angular ships, using what they report', () => {
      expect(describeControl(new FormControl('a', Validators.email), 'Email')).toEqual(['Enter a valid email address.']);
      expect(describeControl(new FormControl('ab', Validators.minLength(8)), 'Password')).toEqual(['Password must be at least 8 characters.']);
      expect(describeControl(new FormControl('ab', Validators.minLength(1)), 'Code')).toEqual([]);
      expect(describeControl(new FormControl('abcdef', Validators.maxLength(5)), 'Code')).toEqual(['Code must be at most 5 characters.']);
      expect(describeControl(new FormControl('abcdef', Validators.maxLength(1)))).toEqual(['Enter at most 1 character.']);
      expect(describeControl(new FormControl(2, Validators.min(5)), 'Quantity')).toEqual(['Quantity must be at least 5.']);
      expect(describeControl(new FormControl(9, Validators.max(5)))).toEqual(['The value must be at most 5.']);
      expect(describeControl(new FormControl('x', Validators.pattern(/^\d+$/)), 'Phone')).toEqual(['Phone is not in the expected format.']);
      expect(describeControl(new FormControl('x', Validators.pattern(/^\d+$/)))).toEqual(['The format is not valid.']);
    });

    it('cover the keys of the library: a mismatch, and the server saying it as it wants', () => {
      const control = new FormControl('x');
      control.setErrors({ mismatch: true });
      expect(describeControl(control)).toEqual(['The values do not match.']);

      control.setErrors({ server: 'That code is taken.' });
      expect(describeControl(control, 'Code')).toEqual(['That code is taken.']);
    });

    it('cover a date that cannot be read, and a date outside its limits, naming the limits as people write dates', () => {
      const control = new FormControl('x');

      control.setErrors({ date: true });
      expect(describeControl(control, 'Start date')).toEqual(['Enter a valid date.']);

      control.setErrors({ dateRange: { min: '2026-01-01', max: '2026-12-31', actual: '2027-02-01' } });
      expect(describeControl(control, 'Start date')).toEqual(['Choose a date from 1 Jan 2026 to 31 Dec 2026.']);

      control.setErrors({ dateRange: { min: '2026-01-01', max: null } });
      expect(describeControl(control)).toEqual(['Choose a date on or after 1 Jan 2026.']);

      control.setErrors({ dateRange: { max: '2026-12-31' } });
      expect(describeControl(control)).toEqual(['Choose a date on or before 31 Dec 2026.']);

      control.setErrors({ dateRange: true });
      expect(describeControl(control)).toEqual(['Choose a date within the allowed range.']);
    });

    it('say one thing for a key it has no words for, once, whatever the key', () => {
      const control = new FormControl('x');
      control.setErrors({ taxNumber: true, another: true });

      expect(describeControl(control)).toEqual(['This value is not valid.']);
    });

    it('say nothing for a control with no errors', () => {
      expect(describeErrors(null, DEFAULT_VALIDATION_MESSAGES, { label: 'Name' })).toEqual([]);
    });
  });

  describe('the order', () => {
    it('is the order of the registry, not the order the errors were found in', () => {
      const control = new FormControl('x');
      control.setErrors({ server: 'Taken.', maxlength: { requiredLength: 1, actualLength: 5 }, required: true, other: true });

      expect(describeControl(control, 'Code')).toEqual(['Code is required.', 'Code must be at most 1 character.', 'Taken.', 'This value is not valid.']);
    });

    it('puts a new key after the ones the defaults have', () => {
      const registry = { ...DEFAULT_VALIDATION_MESSAGES, taxNumber: () => 'Not a tax number.' };
      const errors = { taxNumber: true, required: true };

      expect(describeErrors(errors, registry, { label: undefined })).toEqual(['This field is required.', 'Not a tax number.']);
    });
  });

  describe('provideValidationMessages', () => {
    it('adds a message and replaces one, keeping the rest', () => {
      TestBed.configureTestingModule({
        providers: [provideValidationMessages({ required: () => 'Fill this in.', taxNumber: () => 'Not a tax number.' })],
      });
      const registry = TestBed.inject(VALIDATION_MESSAGES);

      expect(Object.keys(registry)).toEqual([...Object.keys(DEFAULT_VALIDATION_MESSAGES), 'taxNumber']);
      expect(registry['required'](true, { label: 'Name' })).toBe('Fill this in.');
      expect(registry['email'](true, { label: undefined })).toBe('Enter a valid email address.');
    });

    it('can replace the sentence used for what it has no words for', () => {
      TestBed.configureTestingModule({ providers: [provideValidationMessages({ [FALLBACK_MESSAGE_KEY]: () => 'Something is wrong.' })] });

      expect(describeErrors({ unheardOf: true }, TestBed.inject(VALIDATION_MESSAGES), { label: undefined })).toEqual(['Something is wrong.']);
    });
  });
});
