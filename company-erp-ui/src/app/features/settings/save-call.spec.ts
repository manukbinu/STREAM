import { HttpErrorResponse } from '@angular/common/http';
import { ApiError } from '@erp/core';
import { of, throwError } from 'rxjs';
import { saveCall } from './save-call';

describe('saveCall', () => {
  it('is the saved value when it worked', async () => {
    expect(await saveCall(of({ id: 3 }))).toEqual({ ok: true, value: { id: 3 } });
  });

  it('is the words of the server for what no field can take', async () => {
    const result = await saveCall(throwError(() => new ApiError(422, 'theme.limit_reached', 'You can keep at most 20 themes of your own.')));

    expect(result).toEqual({ ok: false, message: 'You can keep at most 20 themes of your own.' });
  });

  it('is the field errors the server gave, beside their fields', async () => {
    const result = await saveCall(throwError(() => new ApiError(400, 'validation_failed', 'Fix it.', { name: ['Say what to call it.'] })));

    expect(result).toEqual({ ok: false, fieldErrors: { name: ['Say what to call it.'] } });
  });

  it('puts a refusal that has only a code on the field the code belongs to', async () => {
    const result = await saveCall(throwError(() => new ApiError(409, 'theme.name_taken', 'You already have a theme with this name.')), { 'theme.name_taken': 'name' });

    expect(result).toEqual({ ok: false, fieldErrors: { name: ['You already have a theme with this name.'] } });
  });

  it('turns whatever failed into words', async () => {
    const result = await saveCall(throwError(() => new HttpErrorResponse({ status: 0 })));

    expect(result.ok).toBe(false);
    expect(result.ok ? '' : (result as { message: string }).message).toContain('cannot be reached');
  });
});
