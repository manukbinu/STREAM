import type { RadioMove } from '../../forms/control/radio-keys';

export type TabsOrientation = 'horizontal' | 'vertical';

/**
 * What a key asks of a row (or column) of tabs, as the WAI-ARIA tabs pattern has it: the arrows along the row move to the next or the
 * previous tab (in a language written right to left the horizontal ones swap, because the next tab is on the left), Home and End go to the
 * first and the last. The arrows across the row are not for the tabs. Any other key is not for them either.
 */
export function tabMove(key: string, orientation: TabsOrientation, rtl: boolean): RadioMove | null {
  switch (key) {
    case 'Home':
      return 'first';
    case 'End':
      return 'last';
    case 'ArrowRight':
      return orientation === 'horizontal' ? (rtl ? 'previous' : 'next') : null;
    case 'ArrowLeft':
      return orientation === 'horizontal' ? (rtl ? 'next' : 'previous') : null;
    case 'ArrowDown':
      return orientation === 'vertical' ? 'next' : null;
    case 'ArrowUp':
      return orientation === 'vertical' ? 'previous' : null;
    default:
      return null;
  }
}
