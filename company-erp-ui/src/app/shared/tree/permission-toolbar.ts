import { Component, computed, inject, input, model, output } from '@angular/core';
import { Button } from '../components/button/button';
import { Icon } from '../components/icon/icon';
import type { IconName } from '../components/icon/icons';
import { FilterBar } from '../data/filter-bar/filter-bar';
import { fillText } from '../data/format';
import { UI_TEXT } from '../ui-text';

/** One entry of the key: the look of a mark, and what it means. */
interface KeyItem {
  readonly state: string;
  readonly icon: IconName | null;
  readonly label: string;
}

/**
 * The strip over the permission matrix (internal to it): a search box that narrows the rows by name, the two buttons that open and close
 * every row, how many permissions there are, and the key to the marks. It owns nothing but what is typed; the matrix does the rest.
 */
@Component({
  selector: 'erp-permission-toolbar',
  imports: [Button, FilterBar, Icon],
  templateUrl: './permission-toolbar.html',
  styleUrl: './permission-toolbar.scss',
})
export class PermissionToolbar {
  protected readonly text = inject(UI_TEXT);

  /** What is typed in the search box. Two-way. */
  readonly filter = model('');
  /** The name of the matrix, which is what the search box filters: "Filter Permissions of the Accountant role". */
  readonly name = input.required<string>();
  /** "12 permissions granted": said politely when it changes. */
  readonly summary = input.required<string>();
  /** The effective view has other marks than the boxes of the grants. */
  readonly effective = input(false);

  readonly expandAll = output<void>();
  readonly collapseAll = output<void>();

  protected readonly filterLabel = computed(() => fillText(this.text.permissionTreeFilter, { name: this.name() }));

  protected readonly key = computed<readonly KeyItem[]>(() =>
    this.effective()
      ? [
          { state: 'role', icon: 'check', label: this.text.permissionTreeKeyRole },
          { state: 'direct-grant', icon: 'user-plus', label: this.text.permissionTreeKeyDirect },
          { state: 'direct-deny', icon: 'ban', label: this.text.permissionTreeKeyDenied },
          { state: 'none', icon: 'minus', label: this.text.permissionTreeKeyNone },
        ]
      : [
          { state: 'granted', icon: 'check', label: this.text.permissionTreeKeyGranted },
          { state: 'covered', icon: 'check', label: this.text.permissionTreeKeyCovered },
          { state: 'off', icon: null, label: this.text.permissionTreeKeyOff },
        ],
  );
}
