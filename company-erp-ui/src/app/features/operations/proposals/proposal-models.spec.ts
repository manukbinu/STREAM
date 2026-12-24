import { gasketOffer, proposalVersion, returnedVersion, sentVersion } from '../../../../testing/proposal';
import {
  PROPOSAL_STATUSES,
  addressesOf,
  isReworded,
  parseDeliveryDays,
  parseValidity,
  parseVat,
  proposalStatus,
  proposalVersionName,
  sendingTrouble,
  validityWords,
  versionDescription,
  versionStanding,
} from './proposal-models';

describe('proposal models', () => {
  it('say where a proposal stands in words', () => {
    expect(Object.values(PROPOSAL_STATUSES).map(({ label }) => label)).toEqual(['Draft', 'Sent', 'Finalised', 'Not accepted']);
    expect(proposalStatus({ status: 'sent', isDeleted: true }).label).toBe('Deleted');
    expect(proposalStatus({ status: 'later' as never, isDeleted: false })).toEqual({ label: 'later', tone: 'neutral' });
  });

  it('say where a version stands on its way to the customer', () => {
    expect(versionStanding(proposalVersion())).toContain('It has not been sent to the customer yet.');
    expect(versionStanding(sentVersion())).toMatch(/^Sent on 23 Dec 2026.* by Ada Lovelace\.$/);
    expect(versionStanding(sentVersion({ sending: 'another_way', sentWay: null }))).toContain('Sent another way');
    expect(versionStanding(sentVersion({ sending: 'sending', sentAt: null }))).toContain('one that has gone does not go twice');
    expect(versionStanding(returnedVersion())).toContain('and it came back');
    expect(versionStanding(proposalVersion({ sending: 'failed', attempts: 3 }))).toBe('It could not be sent (tried 3 times).');
    expect(versionDescription({ ...sentVersion(), total: 2940.3, currency: 'USD', decimals: 2 })).toBe('Sent, USD 2,940.30');
    expect(versionDescription({ ...proposalVersion(), total: null, currency: null, decimals: 2 })).toBe('Not sent yet');
  });

  it('point out only what somebody has to look after', () => {
    expect((['not_sent', 'sending', 'sent', 'failed', 'undelivered', 'another_way'] as const).map((sending) => sendingTrouble({ sending }) !== null)).toEqual([false, true, false, true, true, false]);
  });

  it('name a version and its validity', () => {
    expect(proposalVersionName('PRP-26-00001', 0)).toBe('PRP-26-00001');
    expect(proposalVersionName('PRP-26-00001', 2)).toBe('Revision 2 of PRP-26-00001');
    expect(validityWords({ validityDays: 30, validUntil: '2027-01-22' })).toBe('30 days, until 22 Jan 2027');
    expect(validityWords({ validityDays: 1, validUntil: null })).toBe('1 day');
    expect(validityWords({ validityDays: null, validUntil: null })).toBeNull();
  });

  it('know an item that somebody put in other words', () => {
    expect(isReworded(gasketOffer())).toBe(false);
    expect(isReworded(gasketOffer({ manufacturer: null }))).toBe(true);
    expect(isReworded(gasketOffer({ manufacturer: null, offered: null }))).toBe(false);
  });

  it('read numbers as they are typed, and nothing the server would refuse', () => {
    expect(['1', ' 999 ', '0', '1000', '1.5', '-3', 'x', ''].map(parseValidity)).toEqual([1, 999, null, null, null, null, null, null]);
    expect(['0', '3650', '3651', '2.5'].map(parseDeliveryDays)).toEqual([0, 3650, null, null]);
    expect(['5', '5 %', '0', '12.125', '100', '100.1', '5.0001', '-1', ''].map(parseVat)).toEqual([5, 5, 0, 12.125, 100, null, null, null, null]);
  });

  it('read the addresses of a field, each once', () => {
    expect(addressesOf(' a@example.test, B@example.test;b@example.test\nc@example.test ')).toEqual(['a@example.test', 'B@example.test', 'c@example.test']);
    expect(addressesOf('  ')).toEqual([]);
  });
});
