import type { IconName, StatusTone } from '@erp/ui';
import type { PeriodStatus } from './context-models';

/**
 * How a financial year or period says where it is in its life cycle (docs/adr/0017: Draft, Open, Closed, Locked). The same words, tone and
 * drawing everywhere: the header's period chip, the lists, the records. Colour is never the only sign: there is a drawing, and the word.
 *
 * The icon of a status is the icon of the action that leads to it (opening, closing and locking a year have the same drawings as the buttons).
 */
export interface StatusPresentation {
  readonly label: string;
  readonly tone: StatusTone;
  readonly icon: IconName;
}

export const PERIOD_STATUSES: readonly PeriodStatus[] = ['draft', 'open', 'closed', 'locked'];

const PRESENTATIONS: Readonly<Record<PeriodStatus, StatusPresentation>> = {
  // Never opened: nothing can be posted, and the record can still be changed freely.
  draft: { label: 'Draft', tone: 'neutral', icon: 'pencil' },
  // Accepts transactions.
  open: { label: 'Open', tone: 'success', icon: 'unlock' },
  // Accepts none; whoever may reopen it can.
  closed: { label: 'Closed', tone: 'warning', icon: 'circle-check' },
  // Accepts none, and takes a permission of its own to reopen: the strongest of the three, so the one that looks the most serious.
  locked: { label: 'Locked', tone: 'danger', icon: 'lock' },
};

export const periodStatusPresentation = (status: PeriodStatus): StatusPresentation => PRESENTATIONS[status];

/**
 * A status as the API writes it ("Open", the name of the enum) or as the application does ("open"). Anything else is read as closed: nothing can
 * be posted in it, which is the cautious thing to think of a period one does not recognise.
 */
export function readPeriodStatus(value: unknown): PeriodStatus {
  const status = typeof value === 'string' ? value.toLowerCase() : '';
  return (PERIOD_STATUSES as readonly string[]).includes(status) ? (status as PeriodStatus) : 'closed';
}
