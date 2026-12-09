import type { ConnectedPosition } from '@angular/cdk/overlay';

/** Where a panel sits against the element it belongs to. `start` and `end` follow the reading direction. */
export type PopoverPlacement = 'bottom-start' | 'bottom-end' | 'top-start' | 'top-end' | 'end-start' | 'start-start';

/** Where a tooltip sits against its host, centred on it. */
export type TooltipPlacement = 'top' | 'bottom' | 'start' | 'end';

type Edge = 'start' | 'end';
type Side = 'top' | 'bottom';

// The four ways to hang a panel under or over a trigger, and the two ways to put it beside the trigger.
const below = (edge: Edge): ConnectedPosition => ({ originX: edge, originY: 'bottom', overlayX: edge, overlayY: 'top' });
const above = (edge: Edge): ConnectedPosition => ({ originX: edge, originY: 'top', overlayX: edge, overlayY: 'bottom' });
const afterTrigger = (side: Side): ConnectedPosition => ({ originX: 'end', originY: side, overlayX: 'start', overlayY: side });
const beforeTrigger = (side: Side): ConnectedPosition => ({ originX: 'start', originY: side, overlayX: 'end', overlayY: side });

/**
 * The positions to try, most wanted first. The CDK takes the first that fits in the window; when none does it uses the one that shows
 * most. After the opposite side come the same two on the other edge, so a menu at the right edge of the window opens inwards.
 */
export function popoverPositions(placement: PopoverPlacement): ConnectedPosition[] {
  switch (placement) {
    case 'bottom-start':
      return [below('start'), above('start'), below('end'), above('end')];
    case 'bottom-end':
      return [below('end'), above('end'), below('start'), above('start')];
    case 'top-start':
      return [above('start'), below('start'), above('end'), below('end')];
    case 'top-end':
      return [above('end'), below('end'), above('start'), below('start')];
    case 'end-start':
      return [afterTrigger('top'), beforeTrigger('top'), afterTrigger('bottom'), beforeTrigger('bottom')];
    case 'start-start':
      return [beforeTrigger('top'), afterTrigger('top'), beforeTrigger('bottom'), afterTrigger('bottom')];
  }
}

const centredAbove: ConnectedPosition = { originX: 'center', originY: 'top', overlayX: 'center', overlayY: 'bottom' };
const centredBelow: ConnectedPosition = { originX: 'center', originY: 'bottom', overlayX: 'center', overlayY: 'top' };
const centredBefore: ConnectedPosition = { originX: 'start', originY: 'center', overlayX: 'end', overlayY: 'center' };
const centredAfter: ConnectedPosition = { originX: 'end', originY: 'center', overlayX: 'start', overlayY: 'center' };

/** The opposite side comes second, then the perpendicular ones: a tooltip always finds somewhere to be. */
export function tooltipPositions(placement: TooltipPlacement): ConnectedPosition[] {
  switch (placement) {
    case 'top':
      return [centredAbove, centredBelow, centredAfter, centredBefore];
    case 'bottom':
      return [centredBelow, centredAbove, centredAfter, centredBefore];
    case 'start':
      return [centredBefore, centredAfter, centredAbove, centredBelow];
    case 'end':
      return [centredAfter, centredBefore, centredAbove, centredBelow];
  }
}
