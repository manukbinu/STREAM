import { formatInstant, toInstant } from '@erp/ui';
import type { ActivitySource } from './activity-models';

// What the log says when a service is behind in delivering its entries. Each service keeps what it has to say in its own database until the Audit service
// has it, so a change can be made, and be missing from the log for a while, without anything being lost.

/** A service, as a person names it: `identity` is "Identity". */
export const serviceName = (service: string): string => (service === '' ? service : service.charAt(0).toUpperCase() + service.slice(1));

const count = (number: number, one: string, many: string): string => `${number} ${number === 1 ? one : many}`;

/** How long, in the biggest unit that is whole: "45 seconds", "8 minutes", "2 hours", "3 days". */
export function ageText(seconds: number): string {
  const whole = Math.max(0, Math.floor(seconds));
  if (whole < 60) {
    return count(whole, 'second', 'seconds');
  }
  if (whole < 3_600) {
    return count(Math.floor(whole / 60), 'minute', 'minutes');
  }
  return whole < 86_400 ? count(Math.floor(whole / 3_600), 'hour', 'hours') : count(Math.floor(whole / 86_400), 'day', 'days');
}

/** What is said of one service that is behind: what is waiting, what could not be delivered, or that it has gone quiet. */
export function describeDelivery(source: ActivitySource): string {
  const name = serviceName(source.service);
  const waiting = source.pending > 0;
  const parked = source.parked > 0;
  const age = waiting && source.oldestPendingSeconds !== null ? ` (the oldest ${ageText(source.oldestPendingSeconds)} old)` : '';
  const events = (number: number) => count(number, 'event', 'events');

  if (waiting && parked) {
    return `${name} has ${events(source.pending)} waiting${age}, and ${events(source.parked)} that could not be delivered. The ones waiting will appear here when they arrive; the others will once an administrator has sent them again.`;
  }
  if (waiting) {
    return `${name} has ${events(source.pending)} waiting${age}. ${source.pending === 1 ? 'It' : 'They'} will appear here when ${source.pending === 1 ? 'it arrives' : 'they arrive'}.`;
  }
  if (parked) {
    return `${name} could not deliver ${events(source.parked)}. ${source.parked === 1 ? 'It' : 'They'} will appear here once an administrator has sent ${source.parked === 1 ? 'it' : 'them'} again.`;
  }

  // Nothing is waiting, and the service is still behind: it has stopped saying how it is doing, which is not the same as being all right.
  const reported = toInstant(source.reportedAt);
  return reported === null
    ? `${name} has not said how it is delivering its entries yet, so its newest entries may be missing here.`
    : `${name} has not said how it is delivering its entries since ${formatInstant(reported)}, so its newest entries may be missing here.`;
}

/** One service that is behind, and what to say of it. */
export interface DeliveryNotice {
  readonly service: string;
  readonly text: string;
}

/** The services that are behind, in the order the server gave them: nothing for a log that is up to date. */
export function lateServices(sources: readonly ActivitySource[] | null | undefined): readonly DeliveryNotice[] {
  return (sources ?? []).filter((source) => source.behind).map((source) => ({ service: source.service, text: describeDelivery(source) }));
}
