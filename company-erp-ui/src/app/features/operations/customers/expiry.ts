import { daysBetween, type StatusTone } from '@erp/ui';

/** A document that expires within this many days is pointed out. */
const SOON = 30;

/** What to say beside an expiry date: nothing, that it has passed, or that it is close. Dates are `yyyy-MM-dd`. */
export function expiryNotice(expiryDate: string | null, today: string): { readonly label: string; readonly tone: StatusTone } | null {
  if (expiryDate === null) {
    return null;
  }

  const days = daysBetween(today, expiryDate);
  if (days < 0) {
    return { label: 'Expired', tone: 'danger' };
  }

  return days <= SOON ? { label: 'Expires soon', tone: 'warning' } : null;
}
