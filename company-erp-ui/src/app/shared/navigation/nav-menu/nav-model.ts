import type { UrlTree } from '@angular/router';
import { isIconName, type IconName } from '../../components/icon/icons';

/** What a node of the menu is. The words are the ones the server uses (`module`, `section`, `menu`, `page`), plus `action` for the application's own. */
export type NavNodeKind = 'module' | 'section' | 'menu' | 'page' | 'action';

/**
 * One node of the main menu, in the shape the library draws. The application maps what the server sends to this (`code` to `id`,
 * `name` to `label`, `items` to `children`); the library never knows where it came from.
 *
 * `icon` is a plain string because it arrives as data: a name the library does not have is drawn as a neutral mark, never an error.
 * `id` must be unique in the tree (it is what the menu remembers what is open by).
 */
export interface NavNode {
  readonly id: string;
  readonly label: string;
  readonly kind: NavNodeKind;
  readonly icon?: string | null;
  readonly route?: string | null;
  readonly children?: readonly NavNode[];
  /**
   * For a section the client has not defined yet: it has nothing inside it, and says so in these words ("To be defined") instead of
   * disappearing, so the structure of the module can be seen. Ignored on a node that has children, and on anything but a section.
   */
  readonly placeholder?: string | null;
}

/** How an entry is drawn: a group heading, a sub-heading, a link, a button that opens a list of links, or a button that does something. */
export type NavEntryType = 'module' | 'section' | 'link' | 'expander' | 'action';

/** A node as the menu uses it: normalised, with what it needs to be drawn and walked by keyboard worked out once. Internal. */
export interface NavEntry {
  /** The ids of the node and of everything above it. Unique and stable, so it is what expansion and focus are remembered by. */
  readonly key: string;
  /** What other elements of the menu point at (a heading that names its list, the list an expander opens). Unique among menus on a page. */
  readonly domId: string;
  readonly node: NavNode;
  readonly type: NavEntryType;
  /** `null` when the node has no icon, or one this build does not have. */
  readonly icon: IconName | null;
  /** Whether the entry keeps a place for an icon: a neutral mark stands there when it has none. A page does not. */
  readonly showsIcon: boolean;
  /** Where a link goes (an absolute URL, parsed once). */
  readonly url: UrlTree | null;
  readonly children: readonly NavEntry[];
  /** The expanders this entry sits in, outermost first. They have to be open for it to be seen. */
  readonly expanders: readonly string[];
  /** What a section with nothing in it says instead (see `NavNode.placeholder`). */
  readonly placeholder: string | null;
}

export interface NavTree {
  readonly body: readonly NavEntry[];
  /** The actions at the end of the menu (Logout): drawn below the scrolling list, so they stay in view whatever its length. */
  readonly pinned: readonly NavEntry[];
}

/**
 * Turns the nodes into entries. Whatever cannot be used is left out, so a menu never shows a row that does nothing:
 *
 *  - a module or a section with nothing inside it (a section that has a `placeholder` stays, and says it);
 *  - a menu with a route is a link (its children, if it has any, are ignored); one without a route is an expander over its children,
 *    and is left out when it has none;
 *  - a page or a node of a kind the library does not know is a link when it has a route, and is left out when it has not.
 *
 * Only the actions that end the top level are pinned; one in the middle stays where it is.
 */
export function buildNavTree(nodes: readonly NavNode[], parse: (route: string) => UrlTree, domPrefix: string): NavTree {
  let counter = 0;

  const entry = (node: NavNode, path: string, expanders: readonly string[]): NavEntry | null => {
    const key = path === '' ? node.id : `${path}/${node.id}`;
    const domId = `${domPrefix}-${counter++}`;
    const route = typeof node.route === 'string' && node.route.trim() !== '' ? node.route : null;
    const icon = isIconName(node.icon) ? node.icon : null;
    const base = { key, domId, node, icon, expanders, url: null, children: [] as readonly NavEntry[], placeholder: null as string | null };

    switch (node.kind) {
      case 'module':
      case 'section': {
        const children = list(node.children, key, expanders);
        if (children.length === 0) {
          const placeholder = node.kind === 'section' && typeof node.placeholder === 'string' && node.placeholder.trim() !== '' ? node.placeholder : null;
          return placeholder === null ? null : { ...base, type: 'section', showsIcon: false, children, placeholder };
        }
        return { ...base, type: node.kind, showsIcon: false, children };
      }
      case 'menu': {
        if (route !== null) {
          return { ...base, type: 'link', showsIcon: true, url: parse(route) };
        }
        const children = list(node.children, key, [...expanders, key]);
        return children.length === 0 ? null : { ...base, type: 'expander', showsIcon: true, children };
      }
      case 'action':
        return { ...base, type: 'action', showsIcon: true };
      default:
        // A page, or a kind from a newer server than this build.
        return route === null ? null : { ...base, type: 'link', showsIcon: false, url: parse(route) };
    }
  };

  const list = (items: readonly NavNode[] | undefined, path: string, expanders: readonly string[]): NavEntry[] =>
    (items ?? []).flatMap((node) => entry(node, path, expanders) ?? []);

  const all = list(nodes, '', []);
  let firstPinned = all.length;
  while (firstPinned > 0 && all[firstPinned - 1].type === 'action') {
    firstPinned--;
  }

  return { body: all.slice(0, firstPinned), pinned: all.slice(firstPinned) };
}

/** The entries that can take focus, in the order they are on screen: what the arrow keys walk. What is in a closed expander cannot. */
export function focusableEntries(entries: readonly NavEntry[], open: ReadonlySet<string>): NavEntry[] {
  return entries.flatMap((entry): NavEntry[] => {
    switch (entry.type) {
      case 'module':
      case 'section':
        return focusableEntries(entry.children, open);
      case 'expander':
        return [entry, ...(open.has(entry.key) ? focusableEntries(entry.children, open) : [])];
      default:
        return [entry];
    }
  });
}

/** Every link, in order, whether or not the list it is in is open. */
export function linkEntries(entries: readonly NavEntry[]): NavEntry[] {
  return entries.flatMap((entry): NavEntry[] => (entry.type === 'link' ? [entry] : linkEntries(entry.children)));
}
