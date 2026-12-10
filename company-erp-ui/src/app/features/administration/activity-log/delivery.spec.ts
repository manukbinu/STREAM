import type { ActivitySource } from './activity-models';
import { ageText, describeDelivery, lateServices, serviceName } from './delivery';

const source = (overrides: Partial<ActivitySource> = {}): ActivitySource => ({
  service: 'identity',
  pending: 12,
  parked: 0,
  oldestPendingSeconds: 8 * 60 + 20,
  lastEventAt: '2026-12-10T09:00:00Z',
  reportedAt: '2026-12-10T09:30:00Z',
  behind: true,
  ...overrides,
});

describe('serviceName', () => {
  it('writes the name of a service with a capital', () => {
    expect(serviceName('identity')).toBe('Identity');
    expect(serviceName('Administration')).toBe('Administration');
    expect(serviceName('')).toBe('');
  });
});

describe('ageText', () => {
  it.each([
    [0, '0 seconds'],
    [1, '1 second'],
    [45, '45 seconds'],
    [59.9, '59 seconds'],
    [60, '1 minute'],
    [8 * 60 + 20, '8 minutes'],
    [3_599, '59 minutes'],
    [3_600, '1 hour'],
    [2 * 3_600 + 5, '2 hours'],
    [86_399, '23 hours'],
    [86_400, '1 day'],
    [3 * 86_400, '3 days'],
    [-5, '0 seconds'],
  ])('says %s seconds as %s', (seconds, expected) => {
    expect(ageText(seconds)).toBe(expected);
  });
});

describe('describeDelivery', () => {
  it('says what is waiting, how long the oldest has waited, and that it will arrive', () => {
    expect(describeDelivery(source())).toBe('Identity has 12 events waiting (the oldest 8 minutes old). They will appear here when they arrive.');
  });

  it('says it in the singular for one event', () => {
    expect(describeDelivery(source({ pending: 1, oldestPendingSeconds: 400 }))).toBe('Identity has 1 event waiting (the oldest 6 minutes old). It will appear here when it arrives.');
  });

  it('leaves the age out when the server did not say it', () => {
    expect(describeDelivery(source({ oldestPendingSeconds: null }))).toBe('Identity has 12 events waiting. They will appear here when they arrive.');
  });

  it('says what could not be delivered, and that an administrator has to send it again', () => {
    expect(describeDelivery(source({ pending: 0, parked: 3, oldestPendingSeconds: null }))).toBe(
      'Identity could not deliver 3 events. They will appear here once an administrator has sent them again.',
    );
    expect(describeDelivery(source({ pending: 0, parked: 1, oldestPendingSeconds: null }))).toBe('Identity could not deliver 1 event. It will appear here once an administrator has sent it again.');
  });

  it('says both when some are waiting and some are parked', () => {
    expect(describeDelivery(source({ pending: 2, parked: 1, oldestPendingSeconds: 30 }))).toBe(
      'Identity has 2 events waiting (the oldest 30 seconds old), and 1 event that could not be delivered. The ones waiting will appear here when they arrive; the others will once an administrator has sent them again.',
    );
  });

  it('says a service that has gone quiet may have entries missing, and since when', () => {
    const quiet = describeDelivery(source({ service: 'administration', pending: 0, oldestPendingSeconds: null }));

    expect(quiet).toMatch(/^Administration has not said how it is delivering its entries since \d{1,2} \w{3} 2026, \d{2}:\d{2}, so its newest entries may be missing here\.$/);
  });

  it('says it for a service that has never reported', () => {
    expect(describeDelivery(source({ pending: 0, oldestPendingSeconds: null, reportedAt: null }))).toBe(
      'Identity has not said how it is delivering its entries yet, so its newest entries may be missing here.',
    );
  });
});

describe('lateServices', () => {
  it('is the services that are behind, with what to say of each, in the order the server gave them', () => {
    const late = lateServices([source({ service: 'administration', pending: 1, oldestPendingSeconds: 5 }), source({ service: 'audit', behind: false }), source()]);

    expect(late.map((notice) => notice.service)).toEqual(['administration', 'identity']);
    expect(late[1].text).toContain('12 events waiting');
  });

  it('is nothing for a log that is up to date, and for nothing known', () => {
    expect(lateServices([source({ behind: false })])).toEqual([]);
    expect(lateServices([])).toEqual([]);
    expect(lateServices(null)).toEqual([]);
    expect(lateServices(undefined)).toEqual([]);
  });
});
