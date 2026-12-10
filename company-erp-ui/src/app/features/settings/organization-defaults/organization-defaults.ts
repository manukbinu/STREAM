import { Component, computed, inject, signal } from '@angular/core';
import { ApiError, type PreferenceKey } from '@erp/core';
import { AppearanceSync, appearanceFromPreferences } from '@erp/layout';
import { checkAppearance, type SeedRole } from '@erp/theme';
import {
  Alert,
  Button,
  CancelButton,
  Card,
  Checkbox,
  FormActions,
  NotificationService,
  PERMISSION_CHECKER,
  Page,
  PageHeader,
  SaveButton,
  Skeleton,
  StatusBadge,
  TABS,
} from '@erp/ui';
import { firstValueFrom } from 'rxjs';
import { SETTINGS, SETTINGS_GROUPS, settingsOf, type SettingDefinition } from '../appearance-settings';
import { SettingsApi } from '../settings-api';
import type { OrganizationDefaults } from '../settings-models';
import { SETTINGS_PERMISSIONS } from '../settings-permissions';
import { SettingField } from '../setting-field/setting-field';
import { CustomThemes } from '../themes/custom-themes';
import { EMPTY_FORM, defaultsOf, formOf, placeErrors, policyOf, samePolicy, type DefaultsForm, type PlacedErrors } from './defaults-form';

type Status = 'loading' | 'ready' | 'error';

const NONE: PlacedErrors = { byKey: {}, unplaced: [] };

/**
 * Settings, Organization defaults: for every setting a default (what people start with, until they choose something of their own) and a lock (people
 * cannot change it, and everybody has what is said here, or the application's own where nothing is). The controls are the ones the people's own screens
 * have. The text size and the effects level are accessibility settings: they can have a default and are never locked.
 *
 * What is saved replaces everything the organization said before. The colours are held to what can be read, like a person's own: defaults that cannot be
 * cannot be saved. Leaving with changes that were not saved asks first. The server's own words for what it refuses are shown beside the setting.
 * A second tab holds the themes the organization shares.
 */
@Component({
  selector: 'erp-organization-defaults-page',
  imports: [Alert, Button, CancelButton, Card, Checkbox, CustomThemes, FormActions, Page, PageHeader, SaveButton, SettingField, Skeleton, StatusBadge, TABS],
  templateUrl: './organization-defaults.html',
  styleUrl: './organization-defaults.scss',
})
export class OrganizationDefaultsPage {
  private readonly api = inject(SettingsApi);
  private readonly sync = inject(AppearanceSync);
  private readonly notifications = inject(NotificationService);
  private readonly permissions = inject(PERMISSION_CHECKER);

  protected readonly groups = SETTINGS_GROUPS.map((group) => ({ ...group, settings: settingsOf(group.keys) }));
  protected readonly tab = signal<string | null>('defaults');

  protected readonly status = signal<Status>('loading');
  protected readonly loadFailure = signal<string | null>(null);
  /** What the server holds, which "Discard" goes back to. */
  private readonly saved = signal<OrganizationDefaults>({});
  protected readonly form = signal<DefaultsForm>(EMPTY_FORM);
  protected readonly saving = signal(false);
  /** What the server said was wrong with each setting, until it is changed. */
  protected readonly errors = signal<PlacedErrors>(NONE);
  /** What the server said that is not about one setting. */
  protected readonly failure = signal<string | null>(null);

  protected readonly canEdit = computed(() => this.permissions.can(SETTINGS_PERMISSIONS.organizationDefaults.edit));
  protected readonly policy = computed(() => policyOf(this.form()));
  protected readonly dirty = computed(() => !samePolicy(this.policy(), this.saved()));
  /** The defaults as a person's preferences, read by the contrast guard as the engine reads them. */
  private readonly asPreferences = computed(() => defaultsOf(this.form()));
  protected readonly issues = computed(() => checkAppearance(appearanceFromPreferences(this.asPreferences())));
  /** What is wrong with each colour, in a sentence, under the control that chooses it. */
  protected readonly notes = computed(() => {
    const notes: Partial<Record<SeedRole, string>> = {};
    for (const issue of this.issues()) {
      for (const role of issue.roles) {
        notes[role] ??= issue.summary;
      }
    }
    return notes;
  });
  protected readonly background = computed(() => this.form().values['appearance.background'] ?? null);
  protected readonly canSave = computed(() => this.canEdit() && this.dirty() && this.issues().length === 0 && !this.saving());
  protected readonly lockedSettings = computed(() => SETTINGS.filter((setting) => setting.lockable && this.form().locked.has(setting.key)));
  protected readonly saveStatus = computed(() => {
    if (!this.dirty()) {
      return 'Everything you see here is saved.';
    }
    return this.issues().length > 0 ? 'Some colours cannot be read, so these changes cannot be saved yet.' : 'You have changes that are not saved yet.';
  });

  constructor() {
    void this.load();
  }

  /** The screen is asked about before the person leaves it (`unsavedChangesGuard`). */
  hasUnsavedChanges(): boolean {
    return this.status() === 'ready' && this.dirty();
  }

  protected async load(): Promise<void> {
    this.status.set('loading');
    this.loadFailure.set(null);
    try {
      this.adopt(await firstValueFrom(this.api.organizationDefaults()));
      this.status.set('ready');
    } catch (error) {
      this.loadFailure.set(ApiError.from(error).message);
      this.status.set('error');
    }
  }

  protected value(key: PreferenceKey): string | null {
    return this.form().values[key] ?? null;
  }

  protected isLocked(key: PreferenceKey): boolean {
    return this.form().locked.has(key);
  }

  protected errorsOf(key: PreferenceKey): readonly string[] {
    return this.errors().byKey[key] ?? [];
  }

  protected setValue(key: PreferenceKey, value: string | null): void {
    this.form.update((form) => ({ ...form, values: { ...form.values, [key]: value } }));
    this.forget(key);
  }

  protected setLocked(key: PreferenceKey, locked: boolean): void {
    this.form.update((form) => {
      const next = new Set(form.locked);
      if (locked) {
        next.add(key);
      } else {
        next.delete(key);
      }
      return { ...form, locked: next };
    });
    this.forget(key);
  }

  protected discard(): void {
    this.adopt(this.saved());
  }

  protected async save(): Promise<void> {
    if (!this.canSave()) {
      return;
    }

    this.saving.set(true);
    this.errors.set(NONE);
    this.failure.set(null);
    try {
      const kept = await firstValueFrom(this.api.saveOrganizationDefaults(this.policy()));
      this.adopt(kept);
      this.notifications.success('The organization defaults were saved.');
      // The person who saved them is bound by them too: what applies to them is read again, so their own screens show the new defaults and locks.
      await this.sync.refresh();
    } catch (error) {
      this.refused(ApiError.from(error));
    } finally {
      this.saving.set(false);
    }
  }

  /** What is wrong with a colour, in a sentence, for the control that chooses it. */
  protected noteOf(setting: SettingDefinition): string | undefined {
    return setting.kind === 'colour' ? this.notes()[setting.role] : undefined;
  }

  /** The words under a setting that say whether it has a default and whether it is locked. */
  protected stateOf(setting: SettingDefinition): string {
    const locked = setting.lockable && this.isLocked(setting.key);
    if (this.value(setting.key) === null) {
      return locked ? 'Locked with no default: everybody has the application\'s own.' : 'No default: people start with the application\'s own.';
    }
    return locked ? 'Everybody has this, and nobody can change it.' : 'People start with this, until they choose something of their own.';
  }

  /** What the server holds is what the form shows, and what a discard goes back to. */
  private adopt(policy: OrganizationDefaults): void {
    this.saved.set(policy);
    this.form.set(formOf(policy));
    this.errors.set(NONE);
    this.failure.set(null);
  }

  /** The words are beside the settings they are about, and what no setting can take is said above. */
  private refused(error: ApiError): void {
    const placed = placeErrors(error.fieldErrors);
    this.errors.set(placed);
    const failure = Object.keys(error.fieldErrors).length === 0 ? error.message : placed.unplaced.join(' ');
    this.failure.set(failure === '' ? (Object.keys(placed.byKey).length > 0 ? 'Nothing was saved. Look at the settings marked below.' : error.message) : failure);
  }

  /** What the server said about a setting is an answer to what was sent: it goes when the setting is changed. */
  private forget(key: PreferenceKey): void {
    const { byKey, unplaced } = this.errors();
    if (byKey[key] !== undefined) {
      this.errors.set({ byKey: Object.fromEntries(Object.entries(byKey).filter(([name]) => name !== key)), unplaced });
    }
  }
}
