import { signal } from '@angular/core';
import { TestBed } from '@angular/core/testing';
import { ApiError, WorkingContextStore } from '@erp/core';
import { NotificationService, PERMISSION_CHECKER } from '@erp/ui';
import { of, throwError } from 'rxjs';
import { beforeEach, vi } from 'vitest';
import { expectNoAxeViolations } from '../../../../testing/axe';
import { textOf } from '../../../../testing/dom';
import { BranchSettingsApi, type BranchSettings } from './branch-settings-api';
import { BranchSettingsPage } from './branch-settings-page';

const SETTINGS: BranchSettings = { customers: false, suppliers: false, paymentSchedules: true, termsAndConditions: false, documentTypes: false, version: 7 };

describe('BranchSettingsPage', () => {
  const get = vi.fn<BranchSettingsApi['get']>();
  const save = vi.fn<BranchSettingsApi['save']>();
  const success = vi.fn();
  const error = vi.fn();
  const canEdit = signal(true);

  beforeEach(() => {
    canEdit.set(true);
    get.mockReset().mockReturnValue(of(SETTINGS));
    save.mockReset().mockImplementation((settings) => of({ ...settings, version: settings.version + 1 }));
    success.mockReset();
    error.mockReset();
    TestBed.configureTestingModule({
      providers: [
        { provide: BranchSettingsApi, useValue: { get, save } },
        { provide: PERMISSION_CHECKER, useValue: { can: () => canEdit() } },
        { provide: NotificationService, useValue: { success, error } },
        { provide: WorkingContextStore, useValue: { selection: () => ({ companyId: 1, branchId: 5, yearId: null, periodId: null }), requestSelection: vi.fn() } },
      ],
    });
  });

  async function open() {
    const fixture = TestBed.createComponent(BranchSettingsPage);
    fixture.detectChanges();
    await fixture.whenStable();
    fixture.detectChanges();
    const element = fixture.nativeElement as HTMLElement;
    const toggle = (label: string) => element.querySelector<HTMLInputElement>(`input[role="switch"][aria-label="${label}"]`) as HTMLInputElement;
    return { fixture, element, toggle };
  }

  it('shows a toggle for each list, as the company has chosen', async () => {
    const { element, toggle } = await open();

    expect(toggle('Customer').checked).toBe(false);
    expect(toggle('Supplier').checked).toBe(false);
    expect(toggle('Payment Schedule').checked).toBe(true);
    expect(toggle('Terms and Conditions').checked).toBe(false);
    expect(toggle('Document Type').checked).toBe(false);
    expect(textOf(element)).toContain('All branches');
    expect(textOf(element)).toContain('Branch-wise');
  });

  it('saves a toggle as it is pressed, with the version it was given', async () => {
    const { fixture, toggle } = await open();

    toggle('Customer').click();
    await vi.waitFor(() => expect(success).toHaveBeenCalledTimes(1));
    toggle('Document Type').click();
    fixture.detectChanges();
    await vi.waitFor(() => expect(success).toHaveBeenCalledTimes(2));

    expect(save.mock.calls[0][0]).toEqual({ ...SETTINGS, customers: true });
    expect(save.mock.calls[1][0]).toEqual({ ...SETTINGS, customers: true, documentTypes: true, version: 8 });
  });

  it('says why a save was refused and shows what is saved', async () => {
    save.mockReturnValue(throwError(() => new ApiError(409, 'conflict.stale_record', 'The record was changed by someone else.')));
    const { fixture, toggle } = await open();

    toggle('Customer').click();
    fixture.detectChanges(); // the person sees it move, before the answer comes back
    await vi.waitFor(() => expect(get).toHaveBeenCalledTimes(2));
    fixture.detectChanges();

    expect(error).toHaveBeenCalled();
    await vi.waitFor(() => expect(toggle('Customer').checked).toBe(false));
  });

  it('cannot be changed by someone who may only look', async () => {
    canEdit.set(false);
    const { element, toggle } = await open();

    toggle('Customer').click();

    expect(toggle('Customer').checked).toBe(false);
    expect(save).not.toHaveBeenCalled();
    expect(textOf(element)).toContain('You may not change them');
  });

  it('has no accessibility violations', async () => {
    const { element } = await open();

    await expectNoAxeViolations(element);
  });
});
