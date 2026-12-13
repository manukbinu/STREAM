import { provideHttpClient } from '@angular/common/http';
import { HttpTestingController, provideHttpClientTesting } from '@angular/common/http/testing';
import { TestBed } from '@angular/core/testing';
import { afterEach, beforeEach, vi } from 'vitest';
import { RfqSettingsApi } from './rfq-settings-api';

const URL = '/api/v1/operations/rfq-settings';

describe('RfqSettingsApi', () => {
  let api: RfqSettingsApi;
  let http: HttpTestingController;

  beforeEach(() => {
    TestBed.configureTestingModule({ providers: [provideHttpClient(), provideHttpClientTesting()] });
    api = TestBed.inject(RfqSettingsApi);
    http = TestBed.inject(HttpTestingController);
  });

  afterEach(() => http.verify());

  it('reads what the company has chosen', () => {
    const answer = vi.fn();
    api.get().subscribe(answer);

    const settings = {
      approverRoleId: 4,
      approverRoleName: 'Buyers',
      enquirySubject: 'Our enquiry {number}',
      enquiryBody: null,
      defaultEnquirySubject: 'Request for quotation {number}',
      defaultEnquiryBody: 'Dear Sir or Madam, please reply {replyBy}.',
      version: 7,
    };
    http.expectOne(URL).flush(settings);

    expect(answer).toHaveBeenCalledWith(settings);
  });

  it('asks for the roles that can be chosen', () => {
    api.roles().subscribe();

    const request = http.expectOne(`${URL}/roles`);
    expect(request.request.method).toBe('GET');
    request.flush([{ id: 4, name: 'Buyers' }]);
  });

  it('saves the role, or none, and the words of the enquiry, with the version the choice was read at', () => {
    api.save({ approverRoleId: 9, enquirySubject: 'Enquiry {number}', enquiryBody: 'Reply {replyBy}, please.', version: 7 }).subscribe();
    api.save({ approverRoleId: null, enquirySubject: null, enquiryBody: null, version: 8 }).subscribe();

    const [first, second] = http.match(URL);
    expect(first.request.method).toBe('PUT');
    expect(first.request.body).toEqual({ approverRoleId: 9, enquirySubject: 'Enquiry {number}', enquiryBody: 'Reply {replyBy}, please.', version: 7 });
    expect(second.request.body).toEqual({ approverRoleId: null, enquirySubject: null, enquiryBody: null, version: 8 });
    first.flush({});
    second.flush({});
  });
});
