import { ApiError } from '@erp/core';
import { NEEDS_ACKNOWLEDGEMENT, STALE_ENQUIRY_WORDS, enquiryFailure } from './rfq-enquiry-words';

const refused = (status: number, code: string, message = 'The server says so.') => new ApiError(status, code, message);

describe('enquiryFailure', () => {
  it.each([
    ['rfq_enquiry.being_sent', 'This enquiry is being sent right now. Check again in a moment.'],
    ['rfq_enquiry.already_sent', 'This enquiry has already been sent.'],
    ['rfq_enquiry.locked', 'This enquiry has been sent or is being sent, so it cannot be changed.'],
    ['rfq_enquiry.no_recipient', 'This supplier has no email address on record. Ask whoever keeps the suppliers to add one.'],
    ['rfq_enquiry.supplier_unavailable', 'This supplier can no longer be asked: it has been switched off or removed.'],
    ['rfq_enquiry.not_found', 'That enquiry was not found. The suppliers are shown again as they are now.'],
    ['rfq_enquiry.line_not_supplied', 'A supplier is no longer offered for one of its lines. The suppliers are shown again as they are now: choose again.'],
    ['rfq_enquiry.supplier_not_offered', 'A supplier can no longer be asked about this RFQ. The suppliers are shown again as they are now: choose again.'],
    ['rfq.not_open_for_enquiries', 'This RFQ is not open for enquiries now. It is shown again as it is.'],
  ])('says %s in the words of the tab, and has the tab read again', (code, words) => {
    expect(enquiryFailure(refused(409, code))).toEqual({ text: words, setup: false, reload: true });
  });

  it('says the customer is named, in words that send the person to the warnings, without reading the tab again', () => {
    expect(NEEDS_ACKNOWLEDGEMENT).toBe('rfq_enquiry.needs_acknowledgement');
    expect(enquiryFailure(refused(409, NEEDS_ACKNOWLEDGEMENT))).toEqual({
      text: 'This enquiry names the customer. Look at where, and confirm when you send it.',
      setup: false,
      reload: false,
    });
  });

  it('says what the server said about the subject, which holds the RFQ number the person needs', () => {
    const subject = 'The subject must contain the RFQ number RFQ-12, so that the replies can be found.';

    expect(enquiryFailure(refused(400, 'rfq_enquiry.subject_lacks_number', subject))).toEqual({ text: subject, setup: false, reload: false });
    expect(enquiryFailure(refused(400, 'rfq.enquiry_subject_invalid', subject)).text).toBe(subject);
  });

  it('says the RFQ was changed since the tab was read, and has it read again', () => {
    expect(enquiryFailure(refused(409, 'conflict.stale_record'))).toEqual({ text: STALE_ENQUIRY_WORDS, setup: false, reload: true });
  });

  it.each(['mail.sender_not_configured', 'mail.not_configured', 'mail.secret_unreadable'])('says %s in the words of the mail, with the way to Settings, Mail', (code) => {
    const failure = enquiryFailure(refused(422, code));

    expect(failure.setup).toBe(true);
    expect(failure.reload).toBe(false);
    expect(failure.text).not.toBe('The server says so.');
  });

  it('says what the mail service said when a delivery failed, and offers no link', () => {
    expect(enquiryFailure(refused(422, 'mail.delivery_failed', 'The email could not be sent. The mailbox is full.'))).toEqual({
      text: 'The email could not be sent. The mailbox is full.',
      setup: false,
      reload: false,
    });
  });

  it('says what the server said about anything it has no words for', () => {
    expect(enquiryFailure(refused(422, 'something.new', 'A new thing happened.'))).toEqual({ text: 'A new thing happened.', setup: false, reload: false });
  });

  it('copes with something that is not an ApiError', () => {
    expect(enquiryFailure(new Error('boom')).text).toEqual(expect.any(String));
  });
});
