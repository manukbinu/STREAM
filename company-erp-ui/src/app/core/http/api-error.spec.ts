import { HttpErrorResponse, HttpHeaders } from '@angular/common/http';
import { ApiError } from './api-error';

const failure = (status: number, body: unknown, headers: Record<string, string> = {}) =>
  new HttpErrorResponse({ status, error: body, headers: new HttpHeaders(headers), url: '/api/v1/x' });

describe('ApiError', () => {
  it('reads the stable code and the human detail of a problem document', () => {
    const error = ApiError.from(
      failure(401, { type: 'about:blank', title: 'Authentication is required.', status: 401, detail: 'The username or password is incorrect.', code: 'auth.invalid_credentials', correlationId: 'abc123' }),
    );

    expect(error.status).toBe(401);
    expect(error.code).toBe('auth.invalid_credentials');
    expect(error.message).toBe('The username or password is incorrect.');
    expect(error.correlationId).toBe('abc123');
    expect(error.isUnauthorized).toBe(true);
    expect(error.name).toBe('ApiError');
  });

  it('keeps the messages of each field of a validation problem', () => {
    const error = ApiError.from(failure(400, { status: 400, code: 'bad_request', errors: { newPassword: ['Use at least 10 characters.'], Name: ['Enter a name.', 'Too short.'], bad: [], worse: 'x' } }));

    expect(error.isValidation).toBe(true);
    expect(error.fieldErrors).toEqual({ newPassword: ['Use at least 10 characters.'], Name: ['Enter a name.', 'Too short.'] });
  });

  it('says the server cannot be reached when there was no answer', () => {
    const error = ApiError.from(failure(0, new ProgressEvent('error')), 'my-correlation-id');

    expect(error.isNetworkFailure).toBe(true);
    expect(error.code).toBe('network_error');
    expect(error.message).toContain('cannot be reached');
    expect(error.correlationId).toBe('my-correlation-id');
  });

  it.each([
    [403, 'forbidden', 'You do not have permission to do this.'],
    [404, 'not_found', 'That could not be found. It may have been removed.'],
    [409, 'conflict', 'Someone else changed this at the same time. Reload and try again.'],
    [500, 'internal_error', 'Something went wrong on our side. Try again in a moment.'],
    [502, 'internal_error', 'Something went wrong on our side. Try again in a moment.'],
  ])('has a plain answer for a %i that came with no problem document', (status, code, message) => {
    const error = ApiError.from(failure(status, '<html>Bad gateway</html>'));

    expect(error.code).toBe(code);
    expect(error.message).toBe(message);
  });

  it('knows how long to wait when the server asks for it', () => {
    const error = ApiError.from(failure(429, { code: 'rate_limited', detail: 'Too many attempts.' }, { 'Retry-After': '30' }));

    expect(error.code).toBe('rate_limited');
    expect(error.retryAfterSeconds).toBe(30);
  });

  it('takes the correlation id from the response header when the body has none', () => {
    const error = ApiError.from(failure(500, {}, { 'X-Correlation-Id': 'from-header' }), 'from-request');

    expect(error.correlationId).toBe('from-header');
  });

  it('returns an ApiError as it is, and makes one of anything else', () => {
    const original = new ApiError(400, 'x', 'y');

    expect(ApiError.from(original)).toBe(original);
    expect(ApiError.from(new Error('boom')).code).toBe('unexpected_error');
  });
});
