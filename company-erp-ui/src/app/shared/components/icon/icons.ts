import { ICON_DATA, type IconDrawing } from './icon-data';

/**
 * Every icon the application can show: its name, and the shapes it is drawn with. The set is closed. To add an icon, add its name (as
 * lucide.dev spells it) to `icon-names.json`, in alphabetical order, and run `node tools/generate-icons.mjs --write`, which writes
 * `icon-data.ts` from the icon package. The drawings are data, not components: the package makes every icon a component of about 4 kB,
 * and 70 of them were most of the application's JavaScript. `IconName` is a list the compiler checks.
 */
export type IconName = keyof typeof ICON_DATA;

/** Typed by what a drawing can hold, not by what today's icons happen to hold, so the Icon component can draw any shape it knows. */
export const ICONS: Readonly<Record<IconName, IconDrawing>> = ICON_DATA;

export const ICON_NAMES = Object.keys(ICON_DATA) as readonly IconName[];

/** Whether `name` is in the set. For names that arrive as data, such as the icon the server gives a menu entry. */
export function isIconName(name: string | null | undefined): name is IconName {
  return typeof name === 'string' && Object.hasOwn(ICON_DATA, name);
}
