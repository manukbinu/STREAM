import { humanize, type IconName, type StatusTone } from '@erp/ui';

/** How a kind of activity is said everywhere in the log: in words, with a drawing and a tone. The words are the whole of it; the rest says it again. */
export interface ActivityPresentation {
  readonly label: string;
  readonly tone: StatusTone;
  readonly icon: IconName;
}

/**
 * The drawing and the tone of each kind of activity the platform writes (`ActivityTypes` in the server's contracts). The icon of a life-cycle step is the
 * icon of the status it leads to, as the header and the lists have it. A kind that is not here (a module that arrives later writes its own) is a neutral
 * "something happened", with its name made readable, so that a new kind needs no change here to be shown.
 */
const KNOWN: Readonly<Record<string, readonly [StatusTone, IconName]>> = {
  Login: ['info', 'log-in'],
  Logout: ['neutral', 'log-out'],
  FailedLogin: ['danger', 'triangle-alert'],
  Create: ['success', 'plus'],
  Update: ['info', 'pencil'],
  Delete: ['danger', 'trash-2'],
  Restore: ['success', 'undo-2'],
  ChangeUserRole: ['info', 'users'],
  GrantPermission: ['success', 'key-round'],
  RevokePermission: ['danger', 'ban'],
  ChangeUserStatus: ['info', 'user'],
  ChangePassword: ['info', 'key-round'],
  RequestPasswordReset: ['warning', 'key-round'],
  ResetPassword: ['warning', 'key-round'],
  ChangeUserAccess: ['info', 'shield-check'],
  ChangeActiveCompany: ['neutral', 'building'],
  ChangeActiveBranch: ['neutral', 'map-pin'],
  ChangeActiveFinancialPeriod: ['neutral', 'calendar'],
  OpenFinancialYear: ['success', 'unlock'],
  CloseFinancialYear: ['warning', 'circle-check'],
  LockFinancialYear: ['danger', 'lock'],
  ReopenFinancialYear: ['warning', 'rotate-ccw'],
  OpenFinancialPeriod: ['success', 'unlock'],
  CloseFinancialPeriod: ['warning', 'circle-check'],
  LockFinancialPeriod: ['danger', 'lock'],
  ReopenFinancialPeriod: ['warning', 'rotate-ccw'],
  ChangeStatus: ['info', 'circle-check'],
  ModifyCompany: ['info', 'pencil'],
  ModifyBranch: ['info', 'pencil'],
  ModifyUser: ['info', 'pencil'],
  ModifySettings: ['info', 'settings'],
  SecurityAlert: ['danger', 'triangle-alert'],
  SystemEvent: ['neutral', 'wrench'],
};

export function presentActivity(type: string): ActivityPresentation {
  const [tone, icon] = KNOWN[type] ?? (['neutral', 'history'] as const);
  return { label: humanize(type), tone, icon };
}

/** A kind of record, in words: `FinancialYear` is "Financial year". */
export const entityLabel = (entity: string | null | undefined): string => (entity === null || entity === undefined || entity === '' ? '' : humanize(entity));
