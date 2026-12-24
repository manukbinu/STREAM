import { TestBed } from '@angular/core/testing';
import { beforeEach } from 'vitest';
import { PROPOSAL_NUMBER, gasketOffer, proposalFigures, proposalVersion, returnedVersion, valveOffer } from '../../../../testing/proposal';
import { ProposalDecisions, wordsFor } from './proposal-decisions';

describe('ProposalDecisions', () => {
  let decisions: ProposalDecisions;

  beforeEach(() => {
    decisions = TestBed.runInInjectionContext(() => new ProposalDecisions());
    decisions.fill(proposalVersion());
  });

  it('send back what is saved while nobody changes anything', () => {
    const { validityDays, vatPercent, recipient, terms, words } = proposalVersion();
    expect(decisions.input()).toMatchObject({ validityDays, vatPercent, recipient, terms, words, cc: [] });
    expect(decisions.dirty()).toBe(false);
  });

  it('put into words only what an item says differently', () => {
    const gasket = gasketOffer();
    expect(wordsFor(gasket, gasket)).toEqual([]);
    expect(wordsFor(gasket, { ...gasket, partNumber: null, deliveryDays: 0 })).toEqual([
      { key: 'rfq-101', field: 'part_number', value: null, instead: 'FG-4' },
      { key: 'rfq-101', field: 'delivery_days', value: '0', instead: '14' },
    ]);
    expect(wordsFor(gasketOffer({ offered: null }), gasket)).toEqual([]);
  });

  it('keep one set of words for an item, and none once it reads as offered again', () => {
    const gasket = gasketOffer();
    decisions.reword(gasket, gasket);
    expect(decisions.dirty()).toBe(false);

    decisions.reword(gasket, { ...gasket, manufacturer: 'Other' });
    decisions.reword(gasket, { ...gasket, manufacturer: 'Another' });
    expect(decisions.input().words).toEqual([{ key: 'rfq-101', field: 'manufacturer', value: 'Another', instead: 'Flexa' }]);
    expect(decisions.dirty()).toBe(true);
    decisions.reword(gasket, gasket);
    expect(decisions.input().words).toEqual([]);
  });

  it('leave out the words of an item that is gone and was never saved, and keep the saved ones', () => {
    const [saved, typed] = [{ key: 'rfq-101', field: 'manufacturer', value: null, instead: 'Flexa' } as const, valveOffer()];
    decisions.fill(proposalVersion({ words: [saved] }));
    decisions.reword(typed, { ...typed, description: 'Valve' });
    decisions.follow(proposalFigures({ items: [] }));

    expect(decisions.input().words).toEqual([saved]);
  });

  it('ask nobody about an address, and nothing at all about a version that has gone', () => {
    const before = decisions.asked();
    decisions.form.controls.recipient.setValue('other@example.test');
    expect(decisions.asked()).toBe(before);
    decisions.form.controls.vatPercent.setValue('x');
    expect(decisions.asked()).toBeNull();

    decisions.fill(returnedVersion());
    decisions.form.controls.body.setValue('Again.');
    expect(decisions.asked()).toBe('settled');
    expect(decisions.input()).toMatchObject({ body: 'Again.', words: null, terms: null, validityDays: 30 });
  });

  it('say what the mail still needs', () => {
    expect(decisions.missing(PROPOSAL_NUMBER)).toBeNull();
    decisions.form.patchValue({ recipient: '', subject: 'An offer', body: ' ' });
    expect(Object.keys(decisions.missing(PROPOSAL_NUMBER) ?? {})).toEqual(['recipient', 'subject', 'body']);
  });

  it('know which tab has something wrong once the person was there', () => {
    decisions.form.controls.validityDays.setValue('0');
    expect(decisions.wrong().terms).toBe(false);
    decisions.form.controls.validityDays.markAsTouched();
    expect(decisions.wrong()).toEqual({ items: false, terms: true, message: false });
    decisions.form.controls.cc.setValue(Array.from({ length: 10 }, (_, index) => `a${index}@example.test`).join());
    expect(decisions.form.controls.cc.errors).toEqual({ copies: true });
  });

  it('say which item or which terms the server means', () => {
    const gasket = gasketOffer();
    decisions.reword(gasket, { ...gasket, manufacturer: 'X' });
    const sent = decisions.input();

    expect(decisions.place({ 'words[0].value': ['Too long.'], 'terms[1].body': ['Write the wording.'], subject: ['No.'], 'words[9].value': ['Bad.'] }, sent)).toEqual({
      'Item 1': ['Item 1: Too long.'],
      'The terms "Returns"': ['The terms "Returns": Write the wording.'],
      subject: ['No.'],
      'The items': ['The items: Bad.'],
    });
    expect(decisions.sentences({ terms: ['Too many.'] }, sent)).toEqual(['The terms and conditions: Too many.']);
  });
});
