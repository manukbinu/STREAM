import { FormArray, FormControl, FormGroup, Validators } from '@angular/forms';
import { applyServerErrors } from './server-errors';

describe('applyServerErrors', () => {
  const build = () =>
    new FormGroup({
      currentPassword: new FormControl('', { nonNullable: true, validators: [Validators.required] }),
      newPassword: new FormControl('', { nonNullable: true }),
      settings: new FormGroup({ appearance: new FormGroup({ mode: new FormControl('light', { nonNullable: true }) }) }),
      lines: new FormArray([new FormGroup({ quantity: new FormControl(1, { nonNullable: true }), item: new FormControl('', { nonNullable: true }) })]),
    });

  it('puts the server message on the control it is about, which shows it at once', () => {
    const form = build();

    const unplaced = applyServerErrors(form, { newPassword: ['The password is too short.'] });

    expect(unplaced).toEqual([]);
    expect(form.controls.newPassword.errors).toEqual({ server: 'The password is too short.' });
    expect(form.controls.newPassword.touched).toBe(true);
    expect(form.controls.newPassword.invalid).toBe(true);
  });

  it('matches names without regard to case: the server writes NewPassword, the form newPassword', () => {
    const form = build();

    applyServerErrors(form, { NewPassword: ['Too short.'], CURRENTPASSWORD: ['Wrong.'] });

    expect(form.controls.newPassword.errors).toEqual({ server: 'Too short.' });
    expect(form.controls.currentPassword.errors).toEqual({ required: true, server: 'Wrong.' });
  });

  it('matches names that differ only in style: snake case and camel case', () => {
    const form = build();

    applyServerErrors(form, { new_password: ['Too short.'] });

    expect(form.controls.newPassword.errors).toEqual({ server: 'Too short.' });
  });

  it('follows dotted paths into groups', () => {
    const form = build();

    applyServerErrors(form, { 'Settings.Appearance.Mode': ['Not a mode.'] });

    expect(form.controls.settings.controls.appearance.controls.mode.errors).toEqual({ server: 'Not a mode.' });
  });

  it('follows indexed paths into arrays, in either style', () => {
    const form = build();

    applyServerErrors(form, { 'lines[0].quantity': ['Must be positive.'], 'Lines.0.Item': ['Required.'] });

    expect(form.controls.lines.at(0).controls.quantity.errors).toEqual({ server: 'Must be positive.' });
    expect(form.controls.lines.at(0).controls.item.errors).toEqual({ server: 'Required.' });
  });

  it('copes with a path that starts with the way a JSON body is addressed', () => {
    const form = build();

    applyServerErrors(form, { '$.lines[0].quantity': ['Must be positive.'] });

    expect(form.controls.lines.at(0).controls.quantity.invalid).toBe(true);
  });

  it('accepts a name the server wraps in the name of the request: settings.appearance.mode for a form of appearance.mode', () => {
    const form = new FormGroup({ appearance: new FormGroup({ mode: new FormControl('light', { nonNullable: true }) }) });

    const unplaced = applyServerErrors(form, { 'settings.appearance.mode': ['Not a mode.'], 'request.name': ['Nothing like it.'] });

    expect(form.controls.appearance.controls.mode.errors).toEqual({ server: 'Not a mode.' });
    expect(unplaced).toEqual(['Nothing like it.']);
  });

  it('joins several messages for one field into one', () => {
    const form = build();

    applyServerErrors(form, { newPassword: ['Too short.', 'Needs a digit.'] });

    expect(form.controls.newPassword.errors).toEqual({ server: 'Too short. Needs a digit.' });
  });

  it('returns what it could not place, to be shown above the form', () => {
    const form = build();

    const unplaced = applyServerErrors(form, {
      '': ['The request was refused.'],
      unknownField: ['Nothing like it.'],
      settings: ['A group takes no message.'],
      'lines[5].quantity': ['No such line.'],
      newPassword: ['Too short.'],
    });

    expect(unplaced).toEqual(['The request was refused.', 'Nothing like it.', 'A group takes no message.', 'No such line.']);
    expect(form.controls.newPassword.errors).toEqual({ server: 'Too short.' });
  });

  it('does not put a message on a disabled control: nothing shows it', () => {
    const form = build();
    form.controls.newPassword.disable();

    const unplaced = applyServerErrors(form, { newPassword: ['Too short.'] });

    expect(unplaced).toEqual(['Too short.']);
    expect(form.controls.newPassword.errors).toBeNull();
  });

  it('maps a name the server uses differently, when told how', () => {
    const form = build();

    const unplaced = applyServerErrors(form, { Password: ['Too short.'] }, { aliases: { password: 'newPassword' } });

    expect(unplaced).toEqual([]);
    expect(form.controls.newPassword.errors).toEqual({ server: 'Too short.' });
  });

  it('ignores a field with no message', () => {
    const form = build();

    expect(applyServerErrors(form, { newPassword: [], currentPassword: ['  '] })).toEqual([]);
    expect(form.controls.newPassword.errors).toBeNull();
  });

  it('keeps the control own errors beside the server message', () => {
    const form = build();

    applyServerErrors(form, { currentPassword: ['Wrong.'] });

    expect(form.controls.currentPassword.errors).toEqual({ required: true, server: 'Wrong.' });
  });

  describe('clearing', () => {
    it('is done by changing the value: the server is not a validator, so the control is valid again', () => {
      const form = build();
      applyServerErrors(form, { newPassword: ['Too short.'] });

      form.controls.newPassword.setValue('a-much-longer-one');

      expect(form.controls.newPassword.errors).toBeNull();
      expect(form.controls.newPassword.valid).toBe(true);
    });

    it('is done for the whole form by calling it again: the server`s last word replaces the one before', () => {
      const form = build();
      applyServerErrors(form, { newPassword: ['Too short.'], 'lines[0].quantity': ['Must be positive.'] });

      const unplaced = applyServerErrors(form, { 'lines[0].item': ['Required.'] });

      expect(unplaced).toEqual([]);
      expect(form.controls.newPassword.errors).toBeNull();
      expect(form.controls.lines.at(0).controls.quantity.errors).toBeNull();
      expect(form.controls.lines.at(0).controls.item.errors).toEqual({ server: 'Required.' });
    });

    it('with nothing at all takes the server`s verdict off, and leaves the form`s own errors', () => {
      const form = build();
      applyServerErrors(form, { currentPassword: ['Wrong.'], newPassword: ['Too short.'] });

      applyServerErrors(form, {});
      applyServerErrors(form, undefined);

      expect(form.controls.currentPassword.errors).toEqual({ required: true });
      expect(form.controls.newPassword.errors).toBeNull();
      expect(form.controls.newPassword.valid).toBe(true);
    });

    it('is safe to call again and again with the same answer', () => {
      const form = build();

      for (let call = 0; call < 3; call++) {
        expect(applyServerErrors(form, { newPassword: ['Too short.'], nothing: ['Lost.'] })).toEqual(['Lost.']);
      }

      expect(form.controls.newPassword.errors).toEqual({ server: 'Too short.' });
    });
  });
});
