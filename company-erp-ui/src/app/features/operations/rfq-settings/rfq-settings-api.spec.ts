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
      quotationRoles: [{ id: 9, name: 'Operations managers' }],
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

  it('sends the roles that are told only when it is them that are saved: none is a list too', () => {
    const rest = { approverRoleId: null, enquirySubject: null, enquiryBody: null, version: 7 };
    api.save({ ...rest, quotationRoleIds: [4, 9] }).subscribe();
    api.save({ ...rest, quotationRoleIds: [] }).subscribe();
    api.save(rest).subscribe();

    const requests = http.match(URL);
    expect(requests.map((request) => (request.request.body as { quotationRoleIds?: unknown }).quotationRoleIds)).toEqual([[4, 9], [], undefined]);
    requests.forEach((request) => request.flush({}));
  });

  it('sends the role that approves cost sheets only when it is that one that is saved: 0 is nobody', () => {
    const rest = { approverRoleId: 4, enquirySubject: null, enquiryBody: null, version: 7 };
    api.save({ ...rest, costSheetApproverRoleId: 9 }).subscribe();
    api.save({ ...rest, costSheetApproverRoleId: 0 }).subscribe();
    api.save(rest).subscribe();

    const requests = http.match(URL);
    expect(requests.map((request) => (request.request.body as { costSheetApproverRoleId?: unknown }).costSheetApproverRoleId)).toEqual([9, 0, undefined]);
    requests.forEach((request) => request.flush({}));
  });

  it('asks how the mailbox stands, has it read now, and says that somebody has looked', () => {
    const answer = vi.fn();
    api.mailbox().subscribe(answer);
    api.checkMailbox().subscribe(answer);
    api.mailboxLooked().subscribe(answer);

    const state = { isEnabled: true, address: 'quotes@example.test', isReading: false, lastReadAt: null, problem: null, problemSince: null, unfiledCount: 0, lastUnfiledAt: null };
    for (const [url, method] of [
      [`${URL}/mailbox`, 'GET'],
      [`${URL}/mailbox/check`, 'POST'],
      [`${URL}/mailbox/looked`, 'POST'],
    ]) {
      const request = http.expectOne(url);
      expect(request.request.method).toBe(method);
      request.flush(state);
    }
    expect(answer).toHaveBeenCalledTimes(3);
    expect(answer).toHaveBeenLastCalledWith(state);
  });
});
