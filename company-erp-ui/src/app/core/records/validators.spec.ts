import { FormControl, Validators } from '@angular/forms';
import { requiredText, trimmed } from './validators';

describe('validators that read the text as the server does', () => {
  it('require something other than spaces', () => {
    expect(requiredText(new FormControl('   '))).toEqual({ required: true });
    expect(requiredText(new FormControl(''))).toEqual({ required: true });
    expect(requiredText(new FormControl(' Northwind '))).toBeNull();
  });

  it('check a pattern on the trimmed text', () => {
    const code = trimmed(Validators.pattern(/^[A-Za-z0-9_-]+$/));

    expect(code(new FormControl(' ABC '))).toBeNull();
    expect(code(new FormControl('A B'))).not.toBeNull();
  });

  it('accept an address with spaces around it, and refuse one that is not', () => {
    const email = trimmed(Validators.email);

    expect(email(new FormControl('  ada@example.test '))).toBeNull();
    expect(email(new FormControl('ada'))).not.toBeNull();
    expect(email(new FormControl('   '))).toBeNull();
  });

  it('leave a value that is not text to the validator', () => {
    expect(trimmed(Validators.required)(new FormControl(null))).toEqual({ required: true });
  });
});
