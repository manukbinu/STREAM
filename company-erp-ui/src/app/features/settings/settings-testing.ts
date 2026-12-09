import { signal } from '@angular/core';
import { vi } from 'vitest';
import type { AppearanceSaveResult } from '@erp/layout';
import type { AppearanceStorage } from '@erp/theme';

/** The browser's copy of the appearance, in memory. */
export class MemoryStorage implements AppearanceStorage {
  value: string | null = null;
  read = () => this.value;
  write = (value: string) => {
    this.value = value;
  };
  clear = () => {
    this.value = null;
  };
}

/** Stands in for `AppearanceSync`, so a settings screen can be tested without a server: what it was asked to do is what is asserted. */
export function fakeAppearanceSync() {
  const hasUnsavedChanges = signal(false);
  return {
    hasUnsavedChanges,
    save: vi.fn((): Promise<AppearanceSaveResult> => Promise.resolve({ ok: true })),
    revert: vi.fn(),
    resetToDefaults: vi.fn((): Promise<AppearanceSaveResult> => Promise.resolve({ ok: true })),
  };
}
