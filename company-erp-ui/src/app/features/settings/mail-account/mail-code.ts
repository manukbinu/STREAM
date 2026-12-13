import { toInstant } from '@erp/ui';

/** How many digits the code has: the server's own rule. */
export const CODE_DIGITS = 6;

/** How long a person must wait after a code was sent before they may ask for another: the server's own rule, so the button can say when it will allow it. */
export const CODE_COOLDOWN_SECONDS = 60;

/** Whether `value` is a code as it is written: six digits, with nothing else but spaces round it. */
export function isCode(value: string): boolean {
  return new RegExp(`^\\d{${CODE_DIGITS}}$`).test(value.trim());
}

/**
 * How many whole seconds are left before another code may be asked for, counted from the moment the last one was sent (`codeSentAt`, as the server writes
 * it) to `now` (milliseconds): nothing has been sent, or enough time has passed, is 0. Rounded up, so the button never says 0 while it still refuses.
 */
export function secondsUntilNewCode(codeSentAt: string | null, now: number): number {
  const sent = toInstant(codeSentAt);
  if (sent === null) {
    return 0;
  }

  return Math.max(0, Math.ceil((sent.getTime() + CODE_COOLDOWN_SECONDS * 1000 - now) / 1000));
}
