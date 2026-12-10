import { TestBed } from '@angular/core/testing';
import type { ActivatedRouteSnapshot, RouterStateSnapshot } from '@angular/router';
import { ConfirmService } from '@erp/ui';
import { beforeEach, vi } from 'vitest';
import { unsavedChangesGuard } from './unsaved-changes.guard';

describe('unsavedChangesGuard', () => {
  const ask = vi.fn();

  beforeEach(() => {
    ask.mockReset();
    TestBed.configureTestingModule({ providers: [{ provide: ConfirmService, useValue: { ask } }] });
  });

  const run = (unsaved: boolean) =>
    TestBed.runInInjectionContext(() => unsavedChangesGuard({ hasUnsavedChanges: () => unsaved }, {} as ActivatedRouteSnapshot, {} as RouterStateSnapshot, {} as RouterStateSnapshot));

  it('lets the person leave without a word when there is nothing to lose', async () => {
    expect(await run(false)).toBe(true);
    expect(ask).not.toHaveBeenCalled();
  });

  it('asks first when there are changes that were not saved, and lets the person go if they say so', async () => {
    ask.mockResolvedValue(true);

    expect(await run(true)).toBe(true);
    expect(ask).toHaveBeenCalledWith(expect.objectContaining({ title: 'Discard changes?', confirmLabel: 'Discard', cancelLabel: 'Keep editing', tone: 'danger' }));
  });

  it('keeps the person here when they would rather keep editing', async () => {
    ask.mockResolvedValue(false);

    expect(await run(true)).toBe(false);
  });
});
