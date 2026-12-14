import { TestBed } from '@angular/core/testing';
import type { ActivatedRouteSnapshot, RouterStateSnapshot } from '@angular/router';
import { ConfirmService } from '@erp/ui';
import { beforeEach, vi } from 'vitest';
import { leaveMailConfigurationGuard } from './leave-mail-configuration.guard';

describe('leaveMailConfigurationGuard', () => {
  const ask = vi.fn<ConfirmService['ask']>();

  beforeEach(() => {
    ask.mockReset().mockResolvedValue(true);
    TestBed.configureTestingModule({ providers: [{ provide: ConfirmService, useValue: { ask } }] });
  });

  const leave = (unsaved: boolean) =>
    TestBed.runInInjectionContext(() =>
      leaveMailConfigurationGuard({ hasUnsavedChanges: () => unsaved }, {} as ActivatedRouteSnapshot, {} as RouterStateSnapshot, {} as RouterStateSnapshot),
    );

  it('lets the person go when nothing was changed, without asking', () => {
    expect(leave(false)).toBe(true);
    expect(ask).not.toHaveBeenCalled();
  });

  it('asks first when something was changed and not saved, and goes when the person says it may be lost', async () => {
    expect(await leave(true)).toBe(true);
    expect(ask).toHaveBeenCalledWith(expect.objectContaining({ title: 'Discard changes?', confirmLabel: 'Discard', cancelLabel: 'Keep editing', tone: 'danger' }));
  });

  it('stays when the person would rather keep editing', async () => {
    ask.mockResolvedValue(false);

    expect(await leave(true)).toBe(false);
  });
});
