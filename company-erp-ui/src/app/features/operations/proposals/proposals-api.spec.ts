import { HttpResponse, provideHttpClient } from '@angular/common/http';
import { HttpTestingController, provideHttpClientTesting } from '@angular/common/http/testing';
import { TestBed } from '@angular/core/testing';
import { afterEach, beforeEach } from 'vitest';
import { proposalRfq } from '../../../../testing/proposal';
import type { ProposalInput } from './proposal-models';
import { ProposalsApi } from './proposals-api';

const BASE = '/api/v1/operations/proposals';

describe('ProposalsApi', () => {
  let api: ProposalsApi;
  let http: HttpTestingController;

  beforeEach(() => {
    TestBed.configureTestingModule({ providers: [provideHttpClient(), provideHttpClientTesting()] });
    api = TestBed.inject(ProposalsApi);
    http = TestBed.inject(HttpTestingController);
  });

  afterEach(() => http.verify());

  const input = { validityDays: 30, vatPercent: 5, recipient: 'buyer@example.test', cc: [], words: null, terms: null } as unknown as ProposalInput;
  const sentTo = (url: string) => {
    const { request } = http.expectOne(url);
    return [request.method, request.body];
  };

  it('reads the latest version, an earlier one, and a deleted proposal too', () => {
    api.get(3).subscribe();
    api.get(3, 0).subscribe();

    http.expectOne(`${BASE}/3?includeDeleted=true`);
    http.expectOne((request) => request.url === `${BASE}/3` && request.params.get('revision') === '0');
  });

  it('sends the same input to be worked out, saved, sent and marked as sent', () => {
    const rest = { version: 51, stamp: 's', acknowledgeWarnings: true };
    api.preview(3, input).subscribe();
    api.update(3, { ...input, version: 51 } as never).subscribe();
    api.send(3, { ...input, ...rest }).subscribe();
    api.markSent(3, { ...input, ...rest, way: 'SAP Ariba' }).subscribe();

    expect(sentTo(`${BASE}/3/preview`)).toEqual(['POST', input]);
    expect(sentTo(`${BASE}/3`)).toEqual(['PUT', { ...input, version: 51 }]);
    expect(sentTo(`${BASE}/3/send`)).toEqual(['POST', { ...input, ...rest }]);
    expect(sentTo(`${BASE}/3/mark-sent`)).toEqual(['POST', { ...input, ...rest, way: 'SAP Ariba' }]);
  });

  it('goes through the rounds by the version the person has looked at', () => {
    api.addRevision(3, 52, 'Longer.').subscribe();
    api.removeRevision(3, 1, 60).subscribe();
    api.finalise(3, { version: 52, customerOrderNumber: '45', customerOrderDate: null, fileId: 9 }).subscribe();
    api.notAccept(3, 52, 'Too late').subscribe();
    api.reopen(3, 53, 'By mistake').subscribe();

    expect(sentTo(`${BASE}/3/revisions`)).toEqual(['POST', { version: 52, changeNote: 'Longer.' }]);
    expect(sentTo(`${BASE}/3/revisions/1?version=60`)).toEqual(['DELETE', null]);
    expect(sentTo(`${BASE}/3/finalise`)).toEqual(['POST', { version: 52, customerOrderNumber: '45', customerOrderDate: null, fileId: 9 }]);
    expect(sentTo(`${BASE}/3/not-accepted`)).toEqual(['POST', { version: 52, reason: 'Too late' }]);
    expect(sentTo(`${BASE}/3/reopen`)).toEqual(['POST', { version: 53, reason: 'By mistake' }]);
  });

  it('has the document made of what is on screen, or of what is saved, under the name the server gives it', async () => {
    const made = api.document(3, 'pdf', input);
    const call = http.expectOne(`${BASE}/3/document?format=pdf`);
    expect(call.request.body).toEqual(input);
    call.event(new HttpResponse({ body: new Blob(['x']), headers: call.request.headers.set('Content-Disposition', 'attachment; filename="PRP-26-00001 draft.pdf"') }));
    expect((await made).fileName).toBe('PRP-26-00001 draft.pdf');

    void api.document(3, 'xlsx', null);
    expect(http.expectOne(`${BASE}/3/document?format=xlsx`).request.body).toBeNull();
  });

  it('sends a file ahead, puts it in and takes it out', () => {
    api.upload(new File(['x'], 'a.pdf')).subscribe();
    api.addFile(3, 30).subscribe();
    api.removeFile(3, 30).subscribe();

    expect((http.expectOne('/api/v1/operations/proposal-files').request.body as FormData).get('file')).toBeInstanceOf(File);
    expect(sentTo(`${BASE}/3/files`)).toEqual(['POST', { fileIds: [30] }]);
    expect(sentTo(`${BASE}/3/files/30`)).toEqual(['DELETE', null]);
    expect(api.fileUrl(3, 30)).toBe(`${BASE}/3/files/30`);
  });

  it('finds the RFQs that can be given a proposal, and the ones that have one', () => {
    const found: unknown[] = [];
    api.findRfqs('gask').subscribe((options) => found.push(options));
    api.findProposedRfqs('').subscribe((options) => found.push(options));
    api.rfqById(7).subscribe((option) => found.push(option));
    api.terms().subscribe();

    const calls = http.match((request) => request.url === `${BASE}/rfq-options`);
    expect(calls.map(({ request }) => [request.params.get('search'), request.params.get('proposed'), request.params.get('ids')])).toEqual([['gask', null, null], [null, 'true', null], [null, null, '7']]);
    calls[0].flush([proposalRfq(7)]);
    calls[1].flush([]);
    calls[2].flush([]);
    expect(found).toEqual([[expect.objectContaining({ value: 7, label: 'RFQ-26-00001' })], [], null]);
    http.expectOne('/api/v1/operations/terms-and-conditions/options?for=customer');
  });
});
