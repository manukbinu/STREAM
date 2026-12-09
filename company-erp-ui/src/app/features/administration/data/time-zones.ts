import type { SelectOption } from '@erp/ui';

/** What a browser that cannot list time zones still offers: the zones most companies work in, and UTC, which is what a company uses until it has its own. */
const FALLBACK = ['UTC', 'Africa/Cairo', 'Africa/Johannesburg', 'Africa/Lagos', 'America/Chicago', 'America/Los_Angeles', 'America/New_York', 'America/Sao_Paulo', 'Asia/Dubai', 'Asia/Kolkata', 'Asia/Singapore', 'Asia/Tokyo', 'Australia/Sydney', 'Europe/Berlin', 'Europe/London', 'Europe/Paris'];

/** The IANA time zone ids the browser knows, UTC first. The server accepts exactly the ones its own time zone data knows, which is the same list. */
export function timeZoneOptions(): readonly SelectOption<string>[] {
  const supported = (Intl as { supportedValuesOf?: (key: string) => string[] }).supportedValuesOf;
  const zones = typeof supported === 'function' ? supported('timeZone') : FALLBACK;
  const all = ['UTC', ...zones.filter((zone) => zone !== 'UTC')];
  return all.map((zone) => ({ value: zone, label: zone.replaceAll('_', ' ') }));
}
