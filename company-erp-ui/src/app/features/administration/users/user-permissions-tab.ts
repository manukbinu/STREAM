import { Component, DestroyRef, ElementRef, computed, inject, input, signal, type OnInit } from '@angular/core';
import { takeUntilDestroyed, toSignal } from '@angular/core/rxjs-interop';
import { AbstractControl, FormControl, FormGroup, ReactiveFormsModule, Validators, type ValidationErrors } from '@angular/forms';
import { ApiError } from '@erp/core';
import {
  Alert,
  Button,
  ConfirmService,
  DataCell,
  DataColumn,
  DataTable,
  ModalService,
  NotificationService,
  PermissionIndex,
  RowActions,
  SegmentedControl,
  Select,
  Skeleton,
  StatusBadge,
  Textarea,
  applyServerErrors,
  focusFirstInvalid,
  type PermissionCatalogNode,
  type RowAction,
  type SegmentedOption,
  type SelectOption,
} from '@erp/ui';
import { firstValueFrom, forkJoin } from 'rxjs';
import { textOrNull } from '../data/save-result';
import type { RuleEffect, UserPermissionRule } from '../permission-models';
import { ADMINISTRATION_PERMISSIONS } from '../permissions';
import { PermissionsApi } from '../permissions-api';
import { UserEffectiveView, type EffectiveViewData } from './user-effective-view';

/** What a rule says, in words (the list never says it by colour alone). */
const EFFECTS: Readonly<Record<RuleEffect, { readonly label: string; readonly tone: 'success' | 'danger'; readonly icon: 'circle-check' | 'ban' }>> = {
  grant: { label: 'Allowed', tone: 'success', icon: 'circle-check' },
  deny: { label: 'Taken away', tone: 'danger', icon: 'ban' },
};

const EFFECT_OPTIONS: readonly SegmentedOption<RuleEffect>[] = [
  { value: 'grant', label: 'Allow' },
  { value: 'deny', label: 'Take away' },
];

/** What a node is, for the one who is choosing where a rule goes: a rule on a group covers what is in it. */
const KINDS: Readonly<Record<PermissionCatalogNode['type'], string>> = {
  module: 'Module: everything in it',
  section: 'Section: everything in it',
  menu: 'Menu: every page in it',
  page: 'Page',
};

// Not drawn as a danger button: a list of them would be a column of red, and the question that comes first is what keeps it safe.
const REMOVE: RowAction = { id: 'remove', label: 'Remove', icon: 'trash-2', permission: ADMINISTRATION_PERMISSIONS.userAccess.edit };

/** A reason is needed to take a permission away, and to nothing else. */
function reasonForDeny(control: AbstractControl): ValidationErrors | null {
  return control.parent?.get('effect')?.value === 'deny' && String(control.value ?? '').trim().length === 0 ? { required: true } : null;
}

/** A rule as the list draws it. */
interface RuleRow {
  readonly rule: UserPermissionRule;
  readonly where: string;
  readonly action: string;
  readonly actions: readonly RowAction[];
}

/**
 * The permissions given to one person directly, apart from their roles, as the third tab of the user record (docs/adr/0015): a list of the
 * rules, a small form to add one, and a button that opens what the person may do in the end.
 *
 *  - **A rule** is an action on a node of the catalog: **Allowed** adds a permission a role does not give, **Taken away** removes one a role
 *    does, and beats every role. A rule on a menu, section or module covers everything in it. One rule per place and action: adding another
 *    for the same place replaces it. Taking one away needs a reason, which is kept with the rule.
 *  - **Each add and remove is its own request**, done at once, with a toast; they are not part of the Save of the record the tab is in, and the
 *    tab says so under its heading. What the server refuses (giving what the administrator does not hold, taking a permission from the last
 *    administrator, from oneself, from a person outside their companies) is shown in its own words in an alert that stays.
 *  - **Where** is shown as a path of names ("Administration › Basic › User"), from the catalog, which is read with the rules when the tab is
 *    first shown.
 *  - **Effective permissions** opens a full-screen view of what the person may do and why: the roles, the rules, and what nothing gives.
 */
@Component({
  selector: 'erp-user-permissions-tab',
  imports: [ReactiveFormsModule, Alert, Button, DataCell, DataColumn, DataTable, RowActions, SegmentedControl, Select, Skeleton, StatusBadge, Textarea],
  templateUrl: './user-permissions-tab.html',
  styleUrl: './user-permissions-tab.scss',
})
export class UserPermissionsTab implements OnInit {
  private readonly api = inject(PermissionsApi);
  private readonly confirm = inject(ConfirmService);
  private readonly modals = inject(ModalService);
  private readonly notifications = inject(NotificationService);
  private readonly host = inject<ElementRef<HTMLElement>>(ElementRef);
  private readonly destroyRef = inject(DestroyRef);

  readonly userId = input.required<number>();
  /** The person's name, for the words of the questions and of the full-screen view. */
  readonly userName = input.required<string>();
  /** The person using the screen may add and take away rules (`users.access.edit`) and the record is not just being looked at. */
  readonly editable = input(false);

  protected readonly state = signal<'loading' | 'ready' | 'error'>('loading');
  protected readonly loadFailure = signal<string | null>(null);
  /** What the server said of the last add or remove that it refused. */
  protected readonly refusal = signal<string | null>(null);
  protected readonly adding = signal(false);
  protected readonly removing = signal<number | null>(null);

  private readonly index = signal<PermissionIndex | null>(null);
  private readonly rules = signal<readonly UserPermissionRule[]>([]);

  protected readonly effectOptions = EFFECT_OPTIONS;
  /** What a rule says, in words, with its tone and its drawing. */
  protected readonly effectOf = (row: RuleRow) => EFFECTS[row.rule.effect];

  /** The new rule. Where and what are chosen from the catalog; the reason is needed only to take something away. */
  protected readonly form = new FormGroup({
    node: new FormControl<string | null>(null, { validators: [Validators.required] }),
    action: new FormControl<string | null>(null, { validators: [Validators.required] }),
    effect: new FormControl<RuleEffect>('grant', { nonNullable: true }),
    reason: new FormControl('', { nonNullable: true, validators: [Validators.maxLength(500), reasonForDeny] }),
  });
  private readonly chosenNode = toSignal(this.form.controls.node.valueChanges, { initialValue: this.form.controls.node.value });
  protected readonly denying = toSignal(this.form.controls.effect.valueChanges, { initialValue: this.form.controls.effect.value });

  /** Every node of the catalog, by its path: a rule can go on any of them. */
  protected readonly nodeOptions = computed<readonly SelectOption<string>[]>(() =>
    (this.index()?.items ?? []).map((item) => ({ value: item.code, label: this.pathOf(item.code), description: KINDS[item.node.type] })),
  );
  /** The actions that exist on the node that was chosen. */
  protected readonly actionOptions = computed<readonly SelectOption<string>[]>(() => {
    const item = this.index()?.get(this.chosenNode() ?? '');
    return item === undefined ? [] : item.actions.map((code) => ({ value: code, label: this.actionName(code) }));
  });

  protected readonly rows = computed<readonly RuleRow[]>(() =>
    this.rules().map((rule) => ({
      rule,
      where: this.pathOf(rule.node),
      action: this.actionName(rule.action),
      actions: this.editable() ? [{ ...REMOVE, disabled: this.removing() !== null && this.removing() !== rule.id ? 'Another rule is being taken away.' : false }] : [],
    })),
  );

  protected readonly rowKey = (row: RuleRow): number => row.rule.id;
  protected readonly byPlace = (row: RuleRow): string => `${row.action} on ${row.where}`;

  constructor() {
    // The reason is needed or not as the effect changes, and the action must be one the node has.
    this.form.controls.effect.valueChanges.pipe(takeUntilDestroyed(this.destroyRef)).subscribe(() => this.form.controls.reason.updateValueAndValidity());
    this.form.controls.node.valueChanges.pipe(takeUntilDestroyed(this.destroyRef)).subscribe(() => {
      const action = this.form.controls.action.value;
      if (action !== null && !this.actionOptions().some((option) => option.value === action)) {
        this.form.controls.action.setValue(null);
      }
    });
  }

  /** The inputs are there now: read the catalog and what the person has. */
  ngOnInit(): void {
    void this.load();
  }

  protected retry(): void {
    void this.load();
  }

  /** What the person may do in the end, in a full-screen view over this record. */
  protected showEffective(): void {
    this.modals.open<UserEffectiveView, void, EffectiveViewData>(UserEffectiveView, {
      title: 'Effective permissions',
      description: 'What this person may do, and what decides it: a role, a permission given to them directly, one taken away, or nothing.',
      recordLabel: this.userName(),
      mode: 'view',
      size: 'fullscreen',
      data: { userId: this.userId(), name: this.userName() },
    });
  }

  protected async add(): Promise<void> {
    // What the server said last time was its answer to what was sent then: it is asked again.
    applyServerErrors(this.form, {});
    this.form.markAllAsTouched();
    if (this.form.invalid) {
      focusFirstInvalid(this.host.nativeElement);
      return;
    }

    const { node, action, effect, reason } = this.form.getRawValue();
    const place = `${this.actionName(action as string)} on ${this.pathOf(node as string)}`;
    const replaces = this.rules().some((rule) => rule.node === node && rule.action === action);

    this.adding.set(true);
    this.refusal.set(null);
    try {
      const answer = await firstValueFrom(this.api.setUserRule(this.userId(), { node: node as string, action: action as string, effect, reason: textOrNull(reason) }));
      this.rules.set(answer.rules);
      this.notifications.success(`${replaces ? 'Rule replaced' : 'Rule added'}: ${EFFECTS[effect].label.toLowerCase()}, ${place}.`);
      this.form.reset({ node: null, action: null, effect: 'grant', reason: '' });
    } catch (error) {
      const failure = ApiError.from(error);
      // What the server says of the place or the action goes beside them; everything else is the alert's.
      const unplaced = applyServerErrors(this.form, failure.fieldErrors);
      this.refusal.set(Object.keys(failure.fieldErrors).length === 0 ? failure.message : unplaced.length > 0 ? unplaced.join(' ') : null);
      if (this.refusal() === null) {
        focusFirstInvalid(this.host.nativeElement);
      }
    } finally {
      this.adding.set(false);
    }
  }

  protected act(id: string, row: RuleRow): void {
    if (id === 'remove') {
      void this.remove(row);
    }
  }

  private async remove(row: RuleRow): Promise<void> {
    const taking = row.rule.effect === 'deny';
    const sure = await this.confirm.ask({
      title: taking ? 'Give back what was taken away?' : 'Take this rule away?',
      message: taking
        ? `${this.userName()} gets back ${row.action} on ${row.where}, if one of their roles gives it to them. The reason it was taken away was: ${row.rule.reason ?? 'not given'}.`
        : `${this.userName()} no longer has ${row.action} on ${row.where} through this rule. What their roles give them does not change.`,
      confirmLabel: taking ? 'Give it back' : 'Take the rule away',
      cancelLabel: 'Cancel',
      tone: taking ? 'default' : 'danger',
    });
    if (!sure) {
      return;
    }

    this.removing.set(row.rule.id);
    this.refusal.set(null);
    try {
      this.rules.set((await firstValueFrom(this.api.removeUserRule(this.userId(), row.rule.id))).rules);
      this.notifications.success(taking ? `${row.action} on ${row.where} is given back.` : 'Rule taken away.');
    } catch (error) {
      this.refusal.set(ApiError.from(error).message);
    } finally {
      this.removing.set(null);
    }
  }

  // --- the rest -----------------------------------------------------------------------------------------------------------------

  private async load(): Promise<void> {
    this.state.set('loading');
    try {
      const { catalog, permissions } = await firstValueFrom(forkJoin({ catalog: this.api.catalog(), permissions: this.api.userPermissions(this.userId()) }));
      this.index.set(new PermissionIndex(catalog));
      this.rules.set(permissions.rules);
      this.state.set('ready');
    } catch (error) {
      this.loadFailure.set(ApiError.from(error).message);
      this.state.set('error');
    }
  }

  /** "Administration › Basic › User": where a node is, by names; a node the catalog does not have is its code. */
  private pathOf(code: string): string {
    const index = this.index();
    const item = index?.get(code);
    return index === null || item === undefined ? code : [...index.ancestors(item), item].map((step) => step.node.name).join(' › ');
  }

  private actionName(code: string): string {
    return code === 'all' ? 'All actions' : (this.index()?.columns.find((column) => column.code === code)?.name ?? code);
  }
}
