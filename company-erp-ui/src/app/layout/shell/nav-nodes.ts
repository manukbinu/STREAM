import type { NavigationNode } from '@erp/core';
import type { NavNode } from '@erp/ui';

/** Logout is always the last entry of the main menu, in every layout: it is appended here, never part of what the server sends. */
export const LOGOUT_NODE: NavNode = { id: 'logout', label: 'Logout', kind: 'action', icon: 'log-out' };

function toNavNode(node: NavigationNode): NavNode {
  return {
    id: node.code,
    label: node.name,
    kind: node.kind,
    icon: node.icon,
    route: node.route,
    ...(node.items.length > 0 ? { children: node.items.map(toNavNode) } : {}),
  };
}

/** The menu the server built for the person (modules, then Settings), as the menu component draws it, with Logout last. */
export function toNavNodes(modules: readonly NavigationNode[]): readonly NavNode[] {
  return [...modules.map(toNavNode), LOGOUT_NODE];
}
