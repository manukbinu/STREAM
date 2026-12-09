import { Component, DestroyRef, computed, inject, input, output, signal, type OnInit } from '@angular/core';
import { takeUntilDestroyed } from '@angular/core/rxjs-interop';
import { AbstractControl, FormArray, FormControl, FormGroup, ReactiveFormsModule, type ValidationErrors } from '@angular/forms';
import { Alert, Button, Checkbox, MultiSelect, SegmentedControl, Select, Skeleton, provideValidationMessages, type SegmentedOption, type SelectOption } from '@erp/ui';
import { firstValueFrom } from 'rxjs';
import { ApiError } from '@erp/core';
import { toAccessValue } from './user-access';
import type { AccessCompany, UserAccess } from './user-models';
import { UsersApi } from './users-api';

const BRANCH_SCOPE: readonly SegmentedOption<boolean>[] = [
  { value: true, label: 'All branches' },
  { value: false, label: 'Chosen branches' },
];

/** A company that is ticked with neither all branches nor any branch: nothing the person could use. */
function needsBranches(control: AbstractControl): ValidationErrors | null {
  const company = control.parent;
  return company?.get('assigned')?.value === true && company.get('allBranches')?.value === false && (control.value as readonly number[]).length === 0 ? { noBranches: true } : null;
}

/**
 * The roles, companies and branches of one person, as the third tab of the user record. It exists only once the tab has been shown (the tab
 * creates its content then), reads what the person has and what the person using the screen may offer, and puts it into the form it is given:
 * the form's other half, `UserForm`, saves it.
 *
 *  - What the person using the screen may not manage is shown, switched off, and kept exactly as it is (a role that grants more than they hold,
 *    a company outside their own scope).
 *  - A person who may use every company says so; the lists then only matter if that is ever taken away.
 *  - The default company and branch are where the person starts on their first sign-in.
 */
@Component({
  selector: 'erp-user-access-tab',
  imports: [ReactiveFormsModule, Alert, Button, Checkbox, MultiSelect, SegmentedControl, Select, Skeleton],
  providers: [provideValidationMessages({ noBranches: () => 'Choose at least one branch, or all of them.' })],
  templateUrl: './user-access-tab.html',
  styleUrl: './user-access-tab.scss',
})
export class UserAccessTab implements OnInit {
  private readonly api = inject(UsersApi);
  private readonly destroyRef = inject(DestroyRef);

  readonly userId = input.required<number>();
  /** The form's `access` group: empty until the data arrives, then holding the controls below. */
  readonly group = input.required<FormGroup>();
  /** The person using the screen may change access (and the record is not just being looked at). */
  readonly editable = input(false);
  /** What the server said: needed to turn the form back into a request. */
  readonly loaded = output<UserAccess>();

  protected readonly state = signal<'loading' | 'ready' | 'error'>('loading');
  protected readonly access = signal<UserAccess | null>(null);
  protected readonly failure = signal<string | null>(null);
  /** The form's value as it changes, so what depends on it (the defaults) follows. */
  private readonly value = signal<{ companies: { companyId: number; assigned: boolean; allBranches: boolean; branchIds: number[] }[]; defaultCompanyId: number | null } | null>(null);

  protected readonly branchScope = BRANCH_SCOPE;
  protected readonly roleOptions = computed<readonly SelectOption<number>[]>(() =>
    (this.access()?.roles ?? []).map((role) => ({
      value: role.id,
      label: role.name,
      description: role.isSystem ? 'System role' : role.isActive ? role.code : `${role.code} (switched off)`,
      disabled: !role.assignable,
    })),
  );
  protected readonly branchOptions = (company: AccessCompany): readonly SelectOption<number>[] =>
    company.branches.map((branch) => ({ value: branch.id, label: branch.name, description: branch.isActive ? branch.code : `${branch.code} (switched off)` }));

  protected readonly assignedCompanies = computed(() => {
    const access = this.access();
    const value = this.value();
    if (access === null || value === null) {
      return [];
    }
    return access.companies.filter((company) => value.companies.some((candidate) => candidate.companyId === company.id && candidate.assigned));
  });
  protected readonly defaultCompanyOptions = computed<readonly SelectOption<number>[]>(() => this.assignedCompanies().map((company) => ({ value: company.id, label: company.name, description: company.code })));
  protected readonly defaultBranchOptions = computed<readonly SelectOption<number>[]>(() => {
    const value = this.value();
    const company = this.assignedCompanies().find((candidate) => candidate.id === value?.defaultCompanyId);
    if (company === undefined || value === null) {
      return [];
    }
    const chosen = value.companies.find((candidate) => candidate.companyId === company.id);
    return this.branchOptions(company).filter((option) => chosen?.allBranches === true || chosen?.branchIds.includes(option.value));
  });

  /** The inputs are there now (not in the constructor): read what the person has. */
  ngOnInit(): void {
    void this.load();
  }

  protected companyGroups(): FormGroup[] {
    return ((this.group().get('companies') as FormArray | null)?.controls ?? []) as FormGroup[];
  }

  protected companyOf(index: number): AccessCompany {
    return (this.access() as UserAccess).companies[index];
  }

  protected isAssigned(index: number): boolean {
    return this.value()?.companies[index]?.assigned === true;
  }

  protected isAllBranches(index: number): boolean {
    return this.value()?.companies[index]?.allBranches === true;
  }

  protected retry(): void {
    void this.load();
  }

  private async load(): Promise<void> {
    this.state.set('loading');
    try {
      const access = await firstValueFrom(this.api.access(this.userId()));
      this.build(access);
      this.access.set(access);
      this.state.set('ready');
      this.loaded.emit(access);
    } catch (error) {
      this.failure.set(ApiError.from(error).message);
      this.state.set('error');
    }
  }

  private build(access: UserAccess): void {
    const group = this.group();
    const value = toAccessValue(access);
    const editable = this.editable();

    group.setControl('roleIds', new FormControl<number[]>([...value.roleIds], { nonNullable: true }));
    group.setControl(
      'companies',
      new FormArray(
        access.companies.map((company, index) => {
          const own = value.companies[index];
          const manageable = editable && company.assignable;
          const branchIds = new FormControl<number[]>([...own.branchIds], { nonNullable: true, validators: [needsBranches] });
          const row = new FormGroup({
            companyId: new FormControl(company.id, { nonNullable: true }),
            assigned: new FormControl({ value: own.assigned, disabled: !manageable }, { nonNullable: true }),
            allBranches: new FormControl({ value: own.allBranches, disabled: !manageable }, { nonNullable: true }),
            branchIds,
          });
          if (!manageable) {
            branchIds.disable();
          }
          // Whether the branches are enough depends on the other two controls of the row: look again when one of them changes.
          row.controls.assigned.valueChanges.pipe(takeUntilDestroyed(this.destroyRef)).subscribe(() => branchIds.updateValueAndValidity({ emitEvent: false }));
          row.controls.allBranches.valueChanges.pipe(takeUntilDestroyed(this.destroyRef)).subscribe(() => branchIds.updateValueAndValidity({ emitEvent: false }));
          return row;
        }),
      ),
    );
    group.setControl('defaultCompanyId', new FormControl<number | null>(value.defaultCompanyId));
    group.setControl('defaultBranchId', new FormControl<number | null>(value.defaultBranchId));
    if (!editable) {
      group.disable({ emitEvent: false });
    }
    group.markAsPristine();

    const read = () => this.value.set(group.getRawValue() as never);
    read();
    group.valueChanges.pipe(takeUntilDestroyed(this.destroyRef)).subscribe(read);
    // A company that was unticked cannot stay the default, nor a branch outside the chosen ones.
    group.valueChanges.pipe(takeUntilDestroyed(this.destroyRef)).subscribe(() => this.keepDefaultsValid(group));
  }

  private keepDefaultsValid(group: FormGroup): void {
    const value = this.value();
    if (value === null) {
      return;
    }
    const company = group.get('defaultCompanyId') as FormControl<number | null>;
    const branch = group.get('defaultBranchId') as FormControl<number | null>;
    if (company.value !== null && !this.defaultCompanyOptions().some((option) => option.value === company.value)) {
      company.setValue(null, { emitEvent: false });
      branch.setValue(null, { emitEvent: false });
      this.value.update((current) => (current === null ? current : { ...current, defaultCompanyId: null }));
    }
    if (branch.value !== null && !this.defaultBranchOptions().some((option) => option.value === branch.value)) {
      branch.setValue(null, { emitEvent: false });
    }
  }
}
