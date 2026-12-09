import { periodStatusPresentation, readPeriodStatus, type StatusPresentation } from '@erp/core';
import type { ActionName, IconName, RowAction } from '@erp/ui';

/**
 * The life cycle of a financial year and of a financial period, which are the same (docs/adr/0017):
 *
 * ```
 * Draft ──open──► Open ──close──► Closed ──lock──► Locked
 *                  ▲                 │                │
 *                  └─────reopen──────┘                │
 *                  └──────────reopen (locked)─────────┘
 * ```
 *
 * The status is what the API writes: the name of its enum. Which action is allowed in which status is the plan's table, here once for the two
 * lists, the two records and the Periods tab; the server decides the rest (a year opens only when its periods cover it, closes only when they are
 * all closed): what it refuses is said in its own words.
 */
export type LifecycleStatus = 'Draft' | 'Open' | 'Closed' | 'Locked';

export const LIFECYCLE_STATUSES: readonly LifecycleStatus[] = ['Draft', 'Open', 'Closed', 'Locked'];

/** `close`, not `closeOut`: the verb of the API (`POST /{id}/close`); the button preset is `closeOut`, because `close` dismisses a modal. */
export type LifecycleActionId = 'open' | 'close' | 'lock' | 'reopen';

/** The permission codes of one page (`ADMINISTRATION_PERMISSIONS.financialYear`): the five actions that move a record along. */
export interface LifecyclePermissions {
  readonly open: string;
  readonly close: string;
  readonly lock: string;
  readonly reopen: string;
  readonly reopenLocked: string;
}

/** What a person is allowed: a test for one permission code, or the codes they hold. */
export type Held = ((permission: string) => boolean) | ReadonlySet<string> | readonly string[];

export interface LifecycleAction {
  readonly id: LifecycleActionId;
  /** The button that stands for it (`ACTION_PRESETS`). */
  readonly preset: ActionName;
  /** One word: "Open". A screen adds what it is about: "Open year". */
  readonly label: string;
  readonly icon: IconName;
  /** The permission it takes in the status the record is in: reopening a Locked record is not reopening a Closed one. */
  readonly permission: string;
  /** Where the record is when it is done. */
  readonly leadsTo: LifecycleStatus;
}

export const isLifecycleStatus = (value: unknown): value is LifecycleStatus => (LIFECYCLE_STATUSES as readonly unknown[]).includes(value);

const PRESENTATION = { open: ['open', 'Open', 'unlock', 'Open'], close: ['closeOut', 'Close', 'circle-check', 'Closed'], lock: ['lock', 'Lock', 'lock', 'Locked'], reopen: ['reopen', 'Reopen', 'rotate-ccw', 'Open'] } as const;

function action(id: LifecycleActionId, permission: string): LifecycleAction {
  const [preset, label, icon, leadsTo] = PRESENTATION[id];
  return { id, preset, label, icon, permission, leadsTo };
}

/** The actions a record in `status` can be given, whoever asks, each with the permission it takes. A status nobody knows has none. */
function validActions(status: LifecycleStatus, permissions: LifecyclePermissions): readonly LifecycleAction[] {
  switch (status) {
    case 'Draft':
      return [action('open', permissions.open)];
    case 'Open':
      return [action('close', permissions.close)];
    case 'Closed':
      return [action('lock', permissions.lock), action('reopen', permissions.reopen)];
    case 'Locked':
      return [action('reopen', permissions.reopenLocked)];
    default:
      return [];
  }
}

const holds = (held: Held, permission: string): boolean => (typeof held === 'function' ? held(permission) : Array.isArray(held) ? held.includes(permission) : (held as ReadonlySet<string>).has(permission));

/**
 * The actions of the life cycle that apply to a record in `status` and that the person may do: what the status forbids is not there, and neither is what
 * they hold no permission for. A Closed record can be locked or reopened; a Locked one can only be reopened, with the permission to reopen a locked one.
 *
 * It is the one place that says it, and the lists and the records share it.
 */
export function lifecycleActions(status: LifecycleStatus, held: Held, permissions: LifecyclePermissions): readonly LifecycleAction[] {
  return validActions(status, permissions).filter((candidate) => holds(held, candidate.permission));
}

/**
 * The same actions as the row of a list offers them: the ones the status allows, each with its permission, which the row's menu checks as the person's
 * permissions change (a row is drawn once and the permissions can arrive later). The words are the plain verb; the row's name is added for a screen reader.
 */
export function lifecycleRowActions(status: LifecycleStatus, permissions: LifecyclePermissions): readonly RowAction[] {
  return validActions(status, permissions).map(({ id, label, icon, permission }) => ({ id, label, icon, permission }));
}

/** What a status says about a record, in a word, a drawing and a tone: the same as the header's period chip. The API writes it as "Open". */
export function lifecycleBadge(status: LifecycleStatus | string): StatusPresentation {
  return periodStatusPresentation(readPeriodStatus(status));
}

/** Whether the person may change the record's own fields in this status: all of them while Draft, the name only while Open, none once Closed or Locked. */
export function editableFields(status: LifecycleStatus): 'all' | 'name' | 'none' {
  return status === 'Draft' ? 'all' : status === 'Open' ? 'name' : 'none';
}

/** What a record that is in a given status cannot be given, with the reason a person is told: switched off, deleted, or changed at all. */
export interface BlockedBecauseOfStatus {
  readonly editBlocked: string | undefined;
  readonly deactivateBlocked: string | undefined;
  readonly deleteBlocked: string | undefined;
}

/**
 * Why a row of the list cannot be edited, switched off or deleted in the status it is in, in words (docs/adr/0017): nothing can be changed once it is
 * Closed or Locked, an Open one is not switched off (close it first), and only a Draft, which has never been opened, is deleted.
 */
export function blockedBecauseOf(status: LifecycleStatus, noun: 'year' | 'period'): BlockedBecauseOfStatus {
  return {
    editBlocked: editableFields(status) === 'none' ? `A closed or locked ${noun} cannot be changed. Reopen it first.` : undefined,
    deactivateBlocked: status === 'Open' ? `An open ${noun} cannot be switched off. Close it first.` : undefined,
    deleteBlocked: status === 'Draft' ? undefined : `Only a ${noun} that was never opened can be deleted.`,
  };
}

