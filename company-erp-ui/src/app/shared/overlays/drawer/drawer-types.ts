import type { Injector } from '@angular/core';

/** The edge of the window the drawer comes from. `start` and `end` follow the direction of writing. */
export type DrawerSide = 'start' | 'end' | 'bottom';

/**
 * How big the sheet is: a width from the start or the end, a height from the bottom (the tokens `--erp-drawer-width-*` and
 * `--erp-drawer-height-*`). `full` fills the window. On a phone every drawer fills it, except that one from the bottom is a full-height sheet.
 */
export type DrawerSize = 'sm' | 'md' | 'lg' | 'full';

/** What the header says. A drawer can change it while it is open (`DrawerRef.updateHeader`), for example once what it shows has loaded. */
export interface DrawerHeader {
  readonly title: string;
  readonly description?: string;
}

export interface DrawerConfig<TData = unknown> extends DrawerHeader {
  /** Where it comes from. Default: `end`. */
  readonly side?: DrawerSide;
  /** Default: `md`. */
  readonly size?: DrawerSize;
  /** Anything the content component needs; it reads it as `injectDrawer<TData>().data`. */
  readonly data?: TData;
  /** The injector the content component is created from, so it sees the providers of the screen that opened it. Default: the root. */
  readonly injector?: Injector;
}
