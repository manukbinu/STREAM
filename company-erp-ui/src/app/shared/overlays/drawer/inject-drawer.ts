import { inject } from '@angular/core';
import { DrawerRef } from './drawer-ref';

/**
 * The handle on the drawer this component is inside. Call it in the constructor or a field initialiser, like `inject()`:
 *
 * ```ts
 * protected readonly drawer = injectDrawer<ContextData, ContextChoice>();
 * // drawer.data, drawer.close(choice), drawer.updateHeader({ title: '...' }), ...
 * ```
 *
 * It throws when the component is not inside a drawer, which is a programming error and the clearest way to say so.
 */
export function injectDrawer<TData = unknown, TResult = unknown>(): DrawerRef<TResult, TData> {
  return inject(DrawerRef) as DrawerRef<TResult, TData>;
}
