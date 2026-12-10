// What the Audit service answers under `/api/v1/administration/activity-logs` (camelCase JSON). The log is kept as it was written: nothing here is ever
// changed by a screen, and an entry that is outside what the person may see is not there (a 404, never a 403).

/** One entry of the log, as the list and the history of a record have it. */
export interface ActivityItem {
  readonly id: number;
  /** When it happened: an ISO 8601 text with an offset (UTC). */
  readonly activityDateTime: string;
  /** Who did it. Nothing for what the platform did by itself (the system user is a person with a name of its own). */
  readonly userId: number | null;
  readonly username: string | null;
  /**
   * Where it happened. The names come from what the entry's writer knew when it wrote it, and are nothing when it did not know (the service that keeps
   * the log never asks another one): an entry may have an id and no name. An entry about a company carries that company's own id, one about a branch
   * that branch's own, so that only the people who may see the company or the branch read about it.
   */
  readonly companyId: number | null;
  readonly companyName: string | null;
  readonly branchId: number | null;
  readonly branchName: string | null;
  readonly financialPeriodId: number | null;
  readonly financialPeriodName: string | null;
  /** One of `ActivityTypes` (`Create`, `Update`, `ChangeActiveCompany`, `CloseFinancialPeriod`, ...). */
  readonly activityType: string;
  readonly module: string | null;
  readonly section: string | null;
  /** The kind of record it is about: the name of its class (`FinancialYear`). */
  readonly entity: string | null;
  /** Its id, as text. */
  readonly recordId: string | null;
  readonly actionDescription: string;
  /** The service that raised it (`identity`, `administration`). */
  readonly sourceService: string;
}

/**
 * A page of the list: the entries, newest first, and where to go from here. The cursors are for the server to read, never for a screen to look into.
 *
 * A cursor is nothing when nothing lies that way; a page reached from a cursor can always go back. Entries are ordered by when they happened and not by
 * when they arrived, so an entry that was delivered late takes its place in time, behind a cursor that was already handed out: a page that is read again
 * may differ from the one that was read before, and a screen must not count on Newer undoing Older, nor on a page being as long as it was asked to be.
 */
export interface ActivityPage {
  readonly items: readonly ActivityItem[];
  /** The cursor that asks for the page of older entries (`before`); nothing when there are none. */
  readonly olderCursor: string | null;
  /** The cursor that asks for the page of newer entries (`after`); nothing when there are none. */
  readonly newerCursor: string | null;
}

/** An entry in full. The values are JSON objects: what it was and what it is, the properties that changed on an update, all of them on a create or a delete. */
export interface ActivityDetail extends ActivityItem {
  readonly oldValues: Readonly<Record<string, unknown>> | null;
  readonly newValues: Readonly<Record<string, unknown>> | null;
  /**
   * What the writer knew that is not a value:
   *  - `label` and `labels`: `{ record, company?, branch?, financialPeriod?, values? }`. Every entry names its record (`labels.record`), and the company,
   *    branch or period when the record is one or the entry is a change of the working context. `values` is `{ property: { id: name } }`, the words for
   *    the ids in the old and new values whose writer knew them;
   *  - `reason`, for what takes one (reopening a closed year or period);
   *  - `old` and `new`, for a change of the working context: where the person was (nothing the first time they chose) and where they are, each as
   *    `companyId` and `company`, `branchId` and `branch`, `financialYearId` and `financialYear`, `financialPeriodId` and `financialPeriod`.
   */
  readonly additionalMetadata: Readonly<Record<string, unknown>> | null;
  readonly ipAddress: string | null;
  readonly browser: string | null;
  readonly device: string | null;
  readonly requestId: string | null;
  readonly correlationId: string | null;
  readonly eventId: string | null;
}

/** An entry of the history of one record: the entry, and the names of the properties it changed (alphabetical; none for an entry that changed none). */
export interface RecordHistoryItem extends ActivityItem {
  readonly changedProperties: readonly string[];
}

/** What the filters of the list offer: the kinds of activity, and the values the log holds. */
export interface ActivityMeta {
  readonly activityTypes: readonly string[];
  readonly modules: readonly string[];
  readonly sections: readonly string[];
  readonly entities: readonly string[];
  readonly sourceServices: readonly string[];
}

/** How far behind a service is in delivering its entries to the log. */
export interface ActivitySource {
  readonly service: string;
  /** Entries waiting to be delivered. */
  readonly pending: number;
  /** Entries that were refused so often that they were set aside until an administrator sends them again. */
  readonly parked: number;
  readonly oldestPendingSeconds: number | null;
  readonly lastEventAt: string | null;
  readonly reportedAt: string | null;
  /** The server's judgement: something is parked, or something has waited too long, or the service has gone quiet while it has entries. */
  readonly behind: boolean;
}
