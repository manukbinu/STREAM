import { Component, DestroyRef, computed, inject, input, signal } from '@angular/core';
import { ApiError } from '@erp/core';
import { AppearanceSync } from '@erp/layout';
import { ThemeService } from '@erp/theme';
import {
  Button,
  ConfirmService,
  DataCell,
  DataColumn,
  DataTable,
  ModalService,
  NotificationService,
  PERMISSION_CHECKER,
  RowActions,
  StatusBadge,
  type RowAction,
} from '@erp/ui';
import { firstValueFrom } from 'rxjs';
import { settingOf } from '../appearance-settings';
import { SettingsApi } from '../settings-api';
import type { SettingsTheme } from '../settings-models';
import { SETTINGS_PERMISSIONS } from '../settings-permissions';
import { swatchesOf, themeApplication, themeValuesOf } from '../theme-values';
import { ThemeNameForm, type ThemeNameData } from './theme-name-form';

/** How many themes of their own a person may keep: the server's limit. */
export const MAX_PERSONAL_THEMES = 20;

const APPLY: RowAction = { id: 'apply', label: 'Apply', icon: 'check' };
const RENAME: RowAction = { id: 'rename', label: 'Rename', icon: 'pencil' };
const DELETE: RowAction = { id: 'delete', label: 'Delete', icon: 'trash-2', tone: 'danger' };

/**
 * The named looks: the person's own, and the ones the organization shares. A look is the colours, the colour theme, the depth and the effects: it is saved
 * from what is on screen, applied as a preview (Save keeps it, like anything else on the screen), renamed and deleted (after asking). A person keeps at most
 * 20 of their own, and says so before the server does. Sharing one with everybody, and changing or deleting one of the organization's, are for the
 * people who may change the organization's defaults.
 *
 *  - `all` (the Theme screen) shows both kinds; `organization` (the organization's screen) only the shared ones, and what it saves is for everybody.
 */
@Component({
  selector: 'erp-custom-themes',
  imports: [Button, DataCell, DataColumn, DataTable, RowActions, StatusBadge],
  templateUrl: './custom-themes.html',
  styleUrl: './custom-themes.scss',
})
export class CustomThemes {
  private readonly api = inject(SettingsApi);
  private readonly sync = inject(AppearanceSync);
  private readonly theme = inject(ThemeService);
  private readonly modals = inject(ModalService);
  private readonly confirm = inject(ConfirmService);
  private readonly notifications = inject(NotificationService);
  private readonly permissions = inject(PERMISSION_CHECKER);

  readonly kind = input<'all' | 'organization'>('all');

  private readonly all = signal<readonly SettingsTheme[]>([]);
  protected readonly loading = signal(true);
  protected readonly failure = signal<string | null>(null);
  /** The person is changing a theme (deleting it), which cannot be done twice. */
  protected readonly busy = signal<number | null>(null);
  private destroyed = false;

  protected readonly canShare = computed(() => this.permissions.can(SETTINGS_PERMISSIONS.organizationDefaults.edit));
  protected readonly mine = computed(() => this.all().filter((theme) => theme.scope === 'personal'));
  protected readonly rows = computed(() => (this.kind() === 'organization' ? this.all().filter((theme) => theme.scope === 'organization') : this.all()));
  protected readonly forEverybody = computed(() => this.kind() === 'organization');
  /** A person may keep only so many of their own: the server says no beyond it, and the screen says so first. */
  protected readonly atLimit = computed(() => !this.forEverybody() && this.mine().length >= MAX_PERSONAL_THEMES);
  protected readonly limitMessage = `You can keep at most ${MAX_PERSONAL_THEMES} themes of your own. Delete one to save another.`;
  /** Colours that cannot be read are never put on the page, so they are not saved as a look either. */
  protected readonly unreadable = computed(() => !this.theme.canSave());
  protected readonly canSave = computed(() => !this.atLimit() && !this.unreadable() && !this.loading() && this.failure() === null);
  protected readonly saveLabel = computed(() => (this.forEverybody() ? 'Share the current look' : 'Save the current look'));
  protected readonly emptyDescription = computed(() =>
    this.forEverybody() ? 'Share the look you have now, and everybody can apply it.' : 'Save the look you have now to use it again later.',
  );

  /** What can be done with each theme: apply it, and, for what is the person's to change, rename it and delete it. */
  private readonly actions = computed(() => {
    const map = new Map<number, readonly RowAction[]>();
    for (const theme of this.all()) {
      const own = theme.scope === 'personal';
      map.set(theme.id, own ? [APPLY, RENAME, DELETE] : [APPLY, { ...RENAME, permission: SETTINGS_PERMISSIONS.organizationDefaults.edit }, { ...DELETE, permission: SETTINGS_PERMISSIONS.organizationDefaults.edit }]);
    }
    return map;
  });

  constructor() {
    inject(DestroyRef).onDestroy(() => (this.destroyed = true));
    void this.load();
  }

  protected readonly byId = (theme: SettingsTheme) => theme.id;
  protected readonly actionsOf = (theme: SettingsTheme): readonly RowAction[] => this.actions().get(theme.id) ?? [];
  protected readonly swatches = swatchesOf;
  protected whoFor(theme: SettingsTheme): string {
    return theme.scope === 'organization' ? 'Everybody' : 'Only you';
  }

  protected async load(): Promise<void> {
    this.loading.set(true);
    this.failure.set(null);
    try {
      const themes = await firstValueFrom(this.api.themes());
      if (!this.destroyed) {
        this.all.set(themes);
      }
    } catch (error) {
      if (!this.destroyed) {
        this.failure.set(ApiError.from(error).message);
      }
    } finally {
      if (!this.destroyed) {
        this.loading.set(false);
      }
    }
  }

  /** Names the look on screen and saves it. */
  protected async saveCurrent(): Promise<void> {
    const data: ThemeNameData = {
      values: themeValuesOf(this.theme.settings()),
      canShare: this.canShare(),
      ...(this.forEverybody() ? { scope: 'organization' as const } : {}),
    };
    const ref = this.modals.open<ThemeNameForm, SettingsTheme, ThemeNameData>(ThemeNameForm, {
      mode: 'create',
      size: 'sm',
      title: this.forEverybody() ? 'Share this look' : 'Save this look as a theme',
      data,
    });

    if ((await firstValueFrom(ref.closed, { defaultValue: undefined })) !== undefined) {
      await this.load();
    }
  }

  protected run(action: string, theme: SettingsTheme): void {
    switch (action) {
      case 'apply':
        this.apply(theme);
        break;
      case 'rename':
        void this.rename(theme);
        break;
      case 'delete':
        void this.remove(theme);
        break;
    }
  }

  /** Puts the theme on screen as a preview, which Save keeps. What the organization has set for everybody stays as it is. */
  private apply(theme: SettingsTheme): void {
    const { changes, kept } = themeApplication(theme, (key) => this.sync.base(key), (key) => this.sync.isLocked(key));
    this.sync.previewMany(changes);

    const left = kept.length > 0 ? ` ${kept.map((key) => settingOf(key).label).join(' and ')} stays as your organization set it.` : '';
    this.notifications.info(`${theme.name} is on screen. Save to keep it.${left}`);
  }

  private async rename(theme: SettingsTheme): Promise<void> {
    const ref = this.modals.open<ThemeNameForm, SettingsTheme, ThemeNameData>(ThemeNameForm, { mode: 'edit', size: 'sm', title: 'Rename theme', recordLabel: theme.name, data: { theme } });
    if ((await firstValueFrom(ref.closed, { defaultValue: undefined })) !== undefined) {
      await this.load();
    }
  }

  private async remove(theme: SettingsTheme): Promise<void> {
    const sure = await this.confirm.ask({
      title: 'Delete theme?',
      message:
        theme.scope === 'organization'
          ? `${theme.name} disappears for everybody in the organization. Looks that people saved from it are kept.`
          : `${theme.name} is deleted for good. The look you have on screen now is not changed.`,
      confirmLabel: 'Delete',
      tone: 'danger',
    });
    if (!sure) {
      return;
    }

    this.busy.set(theme.id);
    try {
      await firstValueFrom(this.api.deleteTheme(theme.id), { defaultValue: undefined });
      this.notifications.success(`${theme.name} was deleted.`);
      await this.load();
    } catch (error) {
      this.notifications.error(ApiError.from(error).message);
    } finally {
      this.busy.set(null);
    }
  }
}
