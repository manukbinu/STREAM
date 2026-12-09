import { signal } from '@angular/core';
import { TestBed } from '@angular/core/testing';
import type { ActivatedRouteSnapshot, RouterStateSnapshot } from '@angular/router';
import { AppearanceSync } from '@erp/layout';
import { ConfirmService } from '@erp/ui';
import { vi } from 'vitest';
import { unsavedAppearanceGuard } from './unsaved-appearance.guard';

describe('unsavedAppearanceGuard', () => {
  const unsaved = signal(false);
  const revert = vi.fn();
  const ask = vi.fn();

  beforeEach(() => {
    unsaved.set(false);
    revert.mockClear();
    ask.mockReset();
    TestBed.configureTestingModule({
      providers: [
        { provide: AppearanceSync, useValue: { hasUnsavedChanges: unsaved, revert } },
        { provide: ConfirmService, useValue: { ask } },
      ],
    });
  });

  const run = () =>
    TestBed.runInInjectionContext(() => unsavedAppearanceGuard({}, {} as ActivatedRouteSnapshot, {} as RouterStateSnapshot, {} as RouterStateSnapshot));

  it('lets the person leave without a word when there is nothing to lose', async () => {
    expect(await run()).toBe(true);
    expect(ask).not.toHaveBeenCalled();
  });

  it('asks first when there is a preview that was not kept, and throws it away if the person lets it go', async () => {
    unsaved.set(true);
    ask.mockResolvedValue(true);

    expect(await run()).toBe(true);
    expect(ask).toHaveBeenCalledWith(expect.objectContaining({ title: 'Discard changes?', cancelLabel: 'Keep editing' }));
    expect(revert).toHaveBeenCalledOnce();
  });

  it('keeps the person here, and the preview, when they would rather keep editing', async () => {
    unsaved.set(true);
    ask.mockResolvedValue(false);

    expect(await run()).toBe(false);
    expect(revert).not.toHaveBeenCalled();
  });
});
