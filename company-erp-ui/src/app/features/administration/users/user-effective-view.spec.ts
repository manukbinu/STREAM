import { TestBed } from '@angular/core/testing';
import { ApiError } from '@erp/core';
import { ModalService } from '@erp/ui';
import { Subject, of, throwError } from 'rxjs';
import { afterEach, beforeEach, vi } from 'vitest';
import { expectNoAxeViolations } from '../../../../testing/axe';
import { buttonByName, textOf } from '../../../../testing/dom';
import { COMPANY, effective, permissionCatalog } from '../../../../testing/permissions';
import type { EffectivePermission } from '../permission-models';
import { PermissionsApi } from '../permissions-api';
import { UserEffectiveView, type EffectiveViewData } from './user-effective-view';

const ROWS: readonly EffectivePermission[] = [
  effective(COMPANY, 'view', 'role', ['Accountant']),
  effective(COMPANY, 'edit', 'direct-grant', [`${COMPANY}: Month-end close`]),
  effective(COMPANY, 'delete', 'direct-deny', [`${COMPANY}: Left the finance team`]),
];

describe('UserEffectiveView', () => {
  const catalog = vi.fn();
  const userEffective = vi.fn();

  beforeEach(() => {
    [catalog, userEffective].forEach((call) => call.mockReset());
    catalog.mockReturnValue(of(permissionCatalog()));
    userEffective.mockReturnValue(of(ROWS));
    TestBed.configureTestingModule({ providers: [{ provide: PermissionsApi, useValue: { catalog, userEffective } }] });
  });

  afterEach(() => TestBed.inject(ModalService).closeAll());

  const dialog = () => document.querySelector('[role="dialog"]') as HTMLElement;

  async function settle() {
    for (let round = 0; round < 8; round++) {
      TestBed.tick();
      await Promise.resolve();
    }
  }

  async function open() {
    const ref = TestBed.inject(ModalService).open<UserEffectiveView, void, EffectiveViewData>(UserEffectiveView, {
      title: 'Effective permissions',
      recordLabel: 'Ada Lovelace',
      mode: 'view',
      size: 'fullscreen',
      data: { userId: 41, name: 'Ada Lovelace' },
    });
    await vi.waitFor(() => expect(dialog()).not.toBeNull());
    await settle();
    return ref;
  }

  it('reads the catalog and what the person may do, for the person it was opened for', async () => {
    await open();

    expect(catalog).toHaveBeenCalledOnce();
    expect(userEffective).toHaveBeenCalledExactlyOnceWith(41);
  });

  it('opens at once and says it is loading, and then shows the effective matrix, named for the person', async () => {
    const answer = new Subject<readonly EffectivePermission[]>();
    userEffective.mockReturnValue(answer);
    await open();

    expect(dialog().querySelector('[aria-busy="true"]')).not.toBeNull();
    expect(dialog().querySelector('[role="treegrid"]')).toBeNull();

    answer.next(ROWS);
    answer.complete();
    await vi.waitFor(() => expect(dialog().querySelector('[role="treegrid"]')).not.toBeNull());

    expect(dialog().querySelector('[role="treegrid"]')?.getAttribute('aria-label')).toBe('What Ada Lovelace may do');
    expect(dialog().querySelector('[aria-busy="true"]')).toBeNull();
  });

  it('shows what is allowed, what is taken away and where each comes from, and nothing to tick', async () => {
    await open();
    buttonByName(dialog(), 'Expand all').click();
    await settle();

    expect(dialog().querySelectorAll('input[type="checkbox"]')).toHaveLength(0);
    const cell = (column: string) => {
      const headers = [...dialog().querySelectorAll('thead th')].map((header) => header.textContent?.trim());
      return (dialog().querySelector(`tr[data-code="${COMPANY}"]`) as HTMLElement).children[headers.indexOf(column)] as HTMLElement;
    };
    expect(cell('View').querySelector('.sr')?.textContent).toBe('View on Company: Allowed. From role Accountant');
    expect(cell('Edit').querySelector('.sr')?.textContent).toBe('Edit on Company: Allowed. Given directly on Company: Month-end close');
    expect(cell('Delete').querySelector('.sr')?.textContent).toBe('Delete on Company: Taken away. Taken away directly on Company: Left the finance team');
    expect(textOf(dialog().querySelector('.summary') as HTMLElement)).toBe('2 permissions allowed');
  });

  it('is closed by its one button, which is the filled one', async () => {
    const ref = await open();

    const close = [...dialog().querySelectorAll<HTMLButtonElement>('.footer button')].find((button) => button.textContent?.trim() === 'Close') as HTMLButtonElement;
    expect(close.dataset['variant']).toBe('primary');
    close.click();

    await vi.waitFor(() => expect(dialog()).toBeNull());
    expect(await new Promise((resolve) => ref.closed.subscribe({ complete: () => resolve('closed') }))).toBe('closed');
  });

  it('says why it could not read what the person may do, and tries again', async () => {
    userEffective.mockReturnValueOnce(throwError(() => new ApiError(403, 'forbidden', 'You do not have permission to do this.')));
    await open();
    await vi.waitFor(() => expect(textOf(dialog())).toContain('What this person may do could not be loaded'));
    expect(textOf(dialog())).toContain('You do not have permission to do this.');
    expect(dialog().querySelector('[role="treegrid"]')).toBeNull();

    buttonByName(dialog(), 'Try again').click();

    await vi.waitFor(() => expect(dialog().querySelector('[role="treegrid"]')).not.toBeNull());
    expect(userEffective).toHaveBeenCalledTimes(2);
  });

  it('has nothing an accessibility check can fault', async () => {
    await open();
    buttonByName(dialog(), 'Expand all').click();
    await settle();

    await expectNoAxeViolations(dialog());
  });
});
