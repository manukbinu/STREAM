import { TestBed } from '@angular/core/testing';
import { ApiError } from '@erp/core';
import { ConfirmService, NotificationService } from '@erp/ui';
import { Subject, of, throwError } from 'rxjs';
import { beforeEach, vi } from 'vitest';
import { injectLifecycleCommands, type LifecycleCommands } from './lifecycle-commands';

describe('LifecycleCommands', () => {
  const ask = vi.fn<(options: unknown) => Promise<boolean>>();
  const askReason = vi.fn<(options: unknown) => Promise<string | null>>();
  const toasts = { success: vi.fn(), error: vi.fn() };
  const run = vi.fn();
  const changed = vi.fn();
  const stale = vi.fn();

  beforeEach(() => {
    ask.mockReset().mockResolvedValue(true);
    askReason.mockReset().mockResolvedValue('The auditors found a mistake.');
    toasts.success.mockClear();
    toasts.error.mockClear();
    run.mockReset().mockReturnValue(of(null));
    changed.mockClear();
    stale.mockClear();
    TestBed.configureTestingModule({
      providers: [
        { provide: ConfirmService, useValue: { ask, askReason } },
        { provide: NotificationService, useValue: toasts },
      ],
    });
  });

  const make = (noun: 'year' | 'period' = 'year'): LifecycleCommands => TestBed.runInInjectionContext(() => injectLifecycleCommands({ api: { run }, noun, changed, stale }));
  const YEAR = { id: 5, name: '2026' };

  describe('opening, closing and locking', () => {
    it('asks first, does it, says so, and lets the screen know', async () => {
      const outcome = await make().run('open', YEAR);

      expect(ask).toHaveBeenCalledExactlyOnceWith({ title: 'Open 2026?', message: 'Posting will be allowed in its periods.', confirmLabel: 'Open', cancelLabel: 'Cancel', tone: 'default' });
      expect(run).toHaveBeenCalledExactlyOnceWith('open', 5, undefined);
      expect(toasts.success).toHaveBeenCalledExactlyOnceWith('2026 opened.');
      expect(changed).toHaveBeenCalledOnce();
      expect(outcome).toEqual({ ok: true, record: null });
    });

    it.each([
      ['open', 'Open 2026?', '2026 opened.'],
      ['close', 'Close 2026?', '2026 closed.'],
      ['lock', 'Lock 2026?', '2026 locked.'],
    ] as const)('%s: asks "%s" and says "%s"', async (action, title, done) => {
      await make().run(action, YEAR);

      expect(ask).toHaveBeenCalledWith(expect.objectContaining({ title }));
      expect(run).toHaveBeenCalledWith(action, 5, undefined);
      expect(toasts.success).toHaveBeenCalledWith(done);
    });

    it('says what it is about in the words of a year, and of a period', async () => {
      await make('year').run('close', YEAR);
      await make('period').run('close', { id: 7, name: 'December 2026' });
      await make('year').run('lock', YEAR);
      await make('period').run('lock', { id: 7, name: 'December 2026' });
      await make('period').run('open', { id: 7, name: 'December 2026' });

      const messages = ask.mock.calls.map(([options]) => (options as { message: string }).message);
      expect(messages).toEqual([
        'Every period of it has to be closed or locked first. Nothing is posted in it until it is reopened.',
        'Nothing can be posted in it until it is reopened.',
        'Its periods are locked with it. Only someone who may reopen locked years can open it again.',
        'Only someone who may reopen locked periods can open it again.',
        'Posting will be allowed in December 2026.',
      ]);
    });

    it('asks about locking with the safe answer in front, because it is harder to undo than the rest', async () => {
      await make().run('lock', YEAR);
      await make().run('close', YEAR);

      expect(ask.mock.calls.map(([options]) => (options as { tone: string }).tone)).toEqual(['danger', 'default']);
    });

    it('does nothing at all when the person says no, and says nothing', async () => {
      ask.mockResolvedValue(false);

      const outcome = await make().run('close', YEAR);

      expect(outcome).toEqual({ ok: false });
      expect(run).not.toHaveBeenCalled();
      expect(toasts.success).not.toHaveBeenCalled();
      expect(toasts.error).not.toHaveBeenCalled();
      expect(changed).not.toHaveBeenCalled();
    });
  });

  describe('reopening', () => {
    it('asks for the reason, in words, and sends it', async () => {
      const outcome = await make().run('reopen', YEAR);

      expect(ask).not.toHaveBeenCalled();
      expect(askReason).toHaveBeenCalledExactlyOnceWith({
        title: 'Reopen 2026?',
        message: 'Say why it is being reopened: the reason is kept in the activity log. Its periods stay as they are; each is reopened on its own.',
        label: 'Reason',
        confirmLabel: 'Reopen',
        cancelLabel: 'Cancel',
        maxLength: 500,
      });
      expect(run).toHaveBeenCalledExactlyOnceWith('reopen', 5, 'The auditors found a mistake.');
      expect(toasts.success).toHaveBeenCalledWith('2026 reopened.');
      expect(outcome.ok).toBe(true);
    });

    it('does nothing when the person gives no reason', async () => {
      askReason.mockResolvedValue(null);

      const outcome = await make().run('reopen', YEAR);

      expect(outcome).toEqual({ ok: false });
      expect(run).not.toHaveBeenCalled();
      expect(changed).not.toHaveBeenCalled();
    });

    it('says it in the words of a period, too', async () => {
      await make('period').run('reopen', { id: 7, name: 'December 2026' });

      expect(askReason).toHaveBeenCalledWith(expect.objectContaining({ title: 'Reopen December 2026?', message: 'Say why it is being reopened: the reason is kept in the activity log.' }));
    });
  });

  describe('when the server refuses', () => {
    it('says what it said, and changes nothing', async () => {
      run.mockReturnValue(throwError(() => new ApiError(422, 'financial.year_has_gap', '2026 cannot be opened: there is no period for 1 March to 31 March.')));

      const outcome = await make().run('open', YEAR);

      expect(outcome).toEqual({ ok: false });
      expect(toasts.error).toHaveBeenCalledExactlyOnceWith('2026 cannot be opened: there is no period for 1 March to 31 March.');
      expect(toasts.success).not.toHaveBeenCalled();
      expect(changed).not.toHaveBeenCalled();
      expect(stale).not.toHaveBeenCalled();
    });

    it.each([
      ['financial.periods_not_closed', 'close'],
      ['financial.year_not_open', 'open'],
      ['financial.reason_required', 'reopen'],
      ['financial.year_locked', 'reopen'],
    ] as const)('says %s in the server\'s own words', async (code, action) => {
      run.mockReturnValue(throwError(() => new ApiError(422, code, `Words for ${code}.`)));

      await make().run(action, YEAR);

      expect(toasts.error).toHaveBeenCalledWith(`Words for ${code}.`);
    });

    it('lets the screen load again when the record was changed by someone else, which is what it is out of date about', async () => {
      run.mockReturnValue(throwError(() => new ApiError(409, 'conflict.stale_record', 'The record was changed by someone else. Reload it and try again.')));

      await make().run('close', YEAR);

      expect(toasts.error).toHaveBeenCalledWith('The record was changed by someone else. Reload it and try again.');
      expect(stale).toHaveBeenCalledOnce();
      expect(changed).not.toHaveBeenCalled();
    });

    it('does the same when the record is gone', async () => {
      run.mockReturnValue(throwError(() => new ApiError(404, 'financial_year.not_found', 'That year does not exist.')));

      await make().run('close', YEAR);

      expect(stale).toHaveBeenCalledOnce();
    });

    it('copes with a failure that is not the API\'s', async () => {
      run.mockReturnValue(throwError(() => new Error('boom')));

      const outcome = await make().run('close', YEAR);

      expect(outcome).toEqual({ ok: false });
      expect(toasts.error).toHaveBeenCalledOnce();
    });
  });

  describe('while it is working', () => {
    it('says which record, so that what could be pressed again can be switched off, and says nothing afterwards', async () => {
      const answer = new Subject<null>();
      run.mockReturnValue(answer);
      const commands = make();

      const outcome = commands.run('open', YEAR);
      await vi.waitFor(() => expect(commands.busy()).toBe(5));
      answer.next(null);
      answer.complete();
      await outcome;

      expect(commands.busy()).toBeNull();
    });

    it('is not busy after a refusal either', async () => {
      run.mockReturnValue(throwError(() => new ApiError(422, 'financial.year_has_gap', 'No.')));
      const commands = make();

      await commands.run('open', YEAR);

      expect(commands.busy()).toBeNull();
    });
  });

  it('hands back what the server answered, when it answered with the record', async () => {
    run.mockReturnValue(of({ id: 5, status: 'Open', version: 8 }));

    const outcome = await make().run('open', YEAR);

    expect(outcome).toEqual({ ok: true, record: { id: 5, status: 'Open', version: 8 } });
  });
});
