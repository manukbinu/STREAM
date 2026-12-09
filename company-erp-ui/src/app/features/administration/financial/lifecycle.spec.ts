import { ACTION_PRESETS } from '@erp/ui';
import { LIFECYCLE_STATUSES, blockedBecauseOf, editableFields, isLifecycleStatus, lifecycleActions, lifecycleBadge, lifecycleRowActions, type LifecycleActionId, type LifecyclePermissions, type LifecycleStatus } from './lifecycle';

const P: LifecyclePermissions = { open: 'page.open', close: 'page.close', lock: 'page.lock', reopen: 'page.reopen', reopenLocked: 'page.reopen-locked' };
const EVERYTHING = Object.values(P);

describe('the life cycle of a year or a period', () => {
  describe('which actions a record offers, for each status and each set of permissions', () => {
    // [status, the permissions the person holds, the actions that appear, in the order they are offered]
    const TABLE: readonly (readonly [LifecycleStatus, readonly string[], readonly LifecycleActionId[]])[] = [
      // Draft: it can be opened, and nothing else of the cycle.
      ['Draft', EVERYTHING, ['open']],
      ['Draft', [P.open], ['open']],
      ['Draft', [P.close, P.lock, P.reopen, P.reopenLocked], []],
      ['Draft', [], []],
      // Open: it can be closed. It cannot be opened again, locked or reopened.
      ['Open', EVERYTHING, ['close']],
      ['Open', [P.close], ['close']],
      ['Open', [P.open, P.lock, P.reopen, P.reopenLocked], []],
      ['Open', [], []],
      // Closed: it can be locked, or reopened.
      ['Closed', EVERYTHING, ['lock', 'reopen']],
      ['Closed', [P.lock, P.reopen], ['lock', 'reopen']],
      ['Closed', [P.lock], ['lock']],
      ['Closed', [P.reopen], ['reopen']],
      ['Closed', [P.open, P.close], []],
      // The permission to reopen what is locked is not the permission to reopen what is closed.
      ['Closed', [P.reopenLocked], []],
      ['Closed', [], []],
      // Locked: it can only be reopened, and that takes the permission of its own.
      ['Locked', EVERYTHING, ['reopen']],
      ['Locked', [P.reopenLocked], ['reopen']],
      ['Locked', [P.reopen], []],
      ['Locked', [P.open, P.close, P.lock, P.reopen], []],
      ['Locked', [], []],
    ];

    it.each(TABLE)('%s, holding %j: %j', (status, held, expected) => {
      expect(lifecycleActions(status, new Set(held), P).map((candidate) => candidate.id)).toEqual(expected);
    });

    it('is the same whether the permissions are a set, a list or a test of one code (the person\'s checker)', () => {
      const held = [P.lock, P.reopen];
      const ids = (value: Parameters<typeof lifecycleActions>[1]) => lifecycleActions('Closed', value, P).map((candidate) => candidate.id);

      expect(ids(new Set(held))).toEqual(['lock', 'reopen']);
      expect(ids(held)).toEqual(['lock', 'reopen']);
      expect(ids((code) => held.includes(code))).toEqual(['lock', 'reopen']);
    });

    it('has nothing for a status nobody knows', () => {
      expect(lifecycleActions('Archived' as LifecycleStatus, () => true, P)).toEqual([]);
      expect(lifecycleRowActions('Archived' as LifecycleStatus, P)).toEqual([]);
    });
  });

  describe('what an action is', () => {
    it('is named by its verb, with the button it is drawn as, its drawing and where it leads', () => {
      const [open] = lifecycleActions('Draft', () => true, P);
      const [close] = lifecycleActions('Open', () => true, P);
      const [lock, reopen] = lifecycleActions('Closed', () => true, P);

      expect([open, close, lock, reopen].map(({ id, preset, label, icon, leadsTo }) => ({ id, preset, label, icon, leadsTo }))).toEqual([
        { id: 'open', preset: 'open', label: 'Open', icon: 'unlock', leadsTo: 'Open' },
        { id: 'close', preset: 'closeOut', label: 'Close', icon: 'circle-check', leadsTo: 'Closed' },
        { id: 'lock', preset: 'lock', label: 'Lock', icon: 'lock', leadsTo: 'Locked' },
        { id: 'reopen', preset: 'reopen', label: 'Reopen', icon: 'rotate-ccw', leadsTo: 'Open' },
      ]);
    });

    it('is drawn as a button that exists, with the drawing the button has', () => {
      for (const status of LIFECYCLE_STATUSES) {
        for (const candidate of lifecycleActions(status, () => true, P)) {
          expect(ACTION_PRESETS[candidate.preset].icon).toBe(candidate.icon);
        }
      }
    });

    it('takes, for reopening, the permission that belongs to the status the record is in', () => {
      expect(lifecycleActions('Closed', () => true, P).find((candidate) => candidate.id === 'reopen')?.permission).toBe('page.reopen');
      expect(lifecycleActions('Locked', () => true, P).find((candidate) => candidate.id === 'reopen')?.permission).toBe('page.reopen-locked');
    });
  });

  describe('what a row of a list offers', () => {
    it('is what the status allows, each with its permission, for the row to check as the person\'s permissions change', () => {
      expect(lifecycleRowActions('Closed', P)).toEqual([
        { id: 'lock', label: 'Lock', icon: 'lock', permission: 'page.lock' },
        { id: 'reopen', label: 'Reopen', icon: 'rotate-ccw', permission: 'page.reopen' },
      ]);
      expect(lifecycleRowActions('Locked', P)).toEqual([{ id: 'reopen', label: 'Reopen', icon: 'rotate-ccw', permission: 'page.reopen-locked' }]);
      expect(lifecycleRowActions('Draft', P)).toEqual([{ id: 'open', label: 'Open', icon: 'unlock', permission: 'page.open' }]);
      expect(lifecycleRowActions('Open', P)).toEqual([{ id: 'close', label: 'Close', icon: 'circle-check', permission: 'page.close' }]);
    });
  });

  describe('what it says of itself', () => {
    it.each([
      ['Draft', 'Draft', 'neutral', 'pencil'],
      ['Open', 'Open', 'success', 'unlock'],
      ['Closed', 'Closed', 'warning', 'circle-check'],
      ['Locked', 'Locked', 'danger', 'lock'],
    ] as const)('%s is written %s, in the %s tone, with the drawing %s: the same as the header\'s chip', (status, label, tone, icon) => {
      expect(lifecycleBadge(status)).toEqual({ label, tone, icon });
    });

    it('reads the status however it is spelt, and takes what it does not know for closed', () => {
      expect(lifecycleBadge('open').label).toBe('Open');
      expect(lifecycleBadge('Archived').label).toBe('Closed');
    });

    it('knows the four statuses, and nothing else', () => {
      expect(LIFECYCLE_STATUSES).toEqual(['Draft', 'Open', 'Closed', 'Locked']);
      expect(['Draft', 'Open', 'Closed', 'Locked'].every(isLifecycleStatus)).toBe(true);
      expect(['draft', 'Archived', '', null, 7].some(isLifecycleStatus)).toBe(false);
    });
  });

  describe('what a row cannot be given, and why', () => {
    it('says that a Draft can be changed, switched off and deleted', () => {
      expect(blockedBecauseOf('Draft', 'year')).toEqual({ editBlocked: undefined, deactivateBlocked: undefined, deleteBlocked: undefined });
    });

    it('says that an Open one is not switched off, and not deleted, but can be renamed', () => {
      expect(blockedBecauseOf('Open', 'year')).toEqual({
        editBlocked: undefined,
        deactivateBlocked: 'An open year cannot be switched off. Close it first.',
        deleteBlocked: 'Only a year that was never opened can be deleted.',
      });
    });

    it.each(['Closed', 'Locked'] as const)('says that a %s one cannot be changed or deleted, but can be switched off', (status) => {
      expect(blockedBecauseOf(status, 'period')).toEqual({
        editBlocked: 'A closed or locked period cannot be changed. Reopen it first.',
        deactivateBlocked: undefined,
        deleteBlocked: 'Only a period that was never opened can be deleted.',
      });
    });
  });

  describe('what can still be changed in a record', () => {
    it.each([
      ['Draft', 'all'],
      ['Open', 'name'],
      ['Closed', 'none'],
      ['Locked', 'none'],
    ] as const)('%s: %s', (status, editable) => {
      expect(editableFields(status)).toBe(editable);
    });
  });
});
