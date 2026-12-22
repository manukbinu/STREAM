import { Component, DestroyRef, ElementRef, InjectionToken, afterNextRender, computed, inject, signal, type WritableSignal } from '@angular/core';
import { toSignal } from '@angular/core/rxjs-interop';
import { FormControl, FormGroup, ReactiveFormsModule, Validators } from '@angular/forms';
import {
  Breadcrumb,
  Button,
  CancelButton,
  Card,
  Checkbox,
  FormActions,
  FormGrid,
  FormSpan,
  ModalFooter,
  ModalService,
  NavMenu,
  SaveButton,
  TABS,
  TextInput,
  Textarea,
  injectModal,
  type BreadcrumbItem,
  type NavNode,
  type TabsHeight,
} from '@erp/ui';

/** How many panels of the lazy tabs have been made, which the demonstration shows. */
const PANELS_MADE = new InjectionToken<WritableSignal<number>>('PANELS_MADE');

/** What a panel of the lazy tabs holds: it counts itself, to show that it is not made until its tab is first shown, and not again. */
@Component({
  selector: 'erp-kit-made',
  template: `<p class="made">This panel was made when its tab was first shown, and is kept. Anything typed in it stays.</p>`,
  styles: ':host { display: block; } .made { margin: 0; color: var(--erp-color-text-muted); font-size: var(--erp-font-size-sm); }',
})
export class KitMade {
  constructor() {
    const made = inject(PANELS_MADE);
    afterNextRender(() => made.update((count) => count + 1));
  }
}

/**
 * A record form with tabs, as a modal holds it. The panels are all made at once (`eager`), so the modal is as tall as the tallest of them
 * from the start and does not move when another is chosen; a tab says there is something wrong in it with an icon and, to a screen reader,
 * in words.
 */
@Component({
  selector: 'erp-kit-tabs-modal',
  imports: [ReactiveFormsModule, TABS, TextInput, Textarea, Checkbox, FormGrid, FormSpan, CancelButton, SaveButton, FormActions, ModalFooter],
  template: `
    <erp-tabs label="Company sections" [eager]="true" [(selected)]="tab">
      <erp-tab id="profile" label="Profile" icon="building-2">
        <ng-template erpTabContent>
          <erp-form-grid>
            <erp-text-input label="Company name" [formControl]="form.controls.name" />
            <erp-text-input label="Code" [formControl]="form.controls.code" />
            <erp-checkbox label="Active" [formControl]="form.controls.active" />
          </erp-form-grid>
        </ng-template>
      </erp-tab>
      <erp-tab id="address" label="Address" icon="map-pin" [error]="addressWrong()">
        <ng-template erpTabContent>
          <erp-form-grid>
            <erp-text-input label="Address line 1" erpFormSpan="full" [formControl]="form.controls.line1" />
            <erp-text-input label="Address line 2" erpFormSpan="full" [formControl]="form.controls.line2" />
            <erp-text-input label="City" [formControl]="form.controls.city" />
            <erp-text-input label="State" [formControl]="form.controls.state" />
            <erp-text-input label="Postal code" [formControl]="form.controls.postal" />
            <erp-text-input label="Country" [formControl]="form.controls.country" />
          </erp-form-grid>
        </ng-template>
      </erp-tab>
      <erp-tab id="notes" label="Notes">
        <ng-template erpTabContent>
          <erp-textarea label="Notes" [rows]="3" [formControl]="form.controls.notes" />
        </ng-template>
      </erp-tab>
    </erp-tabs>
    <ng-template erpModalFooter>
      <erp-form-actions>
        <erp-cancel-button (action)="modal.requestClose()" />
        <erp-save-button (action)="save()" />
      </erp-form-actions>
    </ng-template>
  `,
})
export class KitTabsModal {
  protected readonly modal = injectModal<unknown, string>();
  protected readonly tab = signal<string | null>('profile');
  protected readonly form = new FormGroup({
    name: new FormControl('', { nonNullable: true, validators: [Validators.required] }),
    code: new FormControl('', { nonNullable: true, validators: [Validators.required] }),
    active: new FormControl(true, { nonNullable: true }),
    line1: new FormControl('', { nonNullable: true }),
    line2: new FormControl('', { nonNullable: true }),
    city: new FormControl('', { nonNullable: true, validators: [Validators.required] }),
    state: new FormControl('', { nonNullable: true }),
    postal: new FormControl('', { nonNullable: true }),
    country: new FormControl('', { nonNullable: true }),
    notes: new FormControl('', { nonNullable: true }),
  });
  private readonly events = toSignal(this.form.events);
  /** The tab is marked when the person has been through a field of it that is wrong, or has tried to save. */
  protected readonly addressWrong = computed(() => {
    this.events();
    return this.form.controls.city.invalid && this.form.controls.city.touched;
  });

  constructor() {
    this.form.valueChanges.subscribe(() => this.modal.setDirty());
  }

  protected save(): void {
    this.form.markAllAsTouched();
    if (this.form.valid) {
      this.modal.close('saved');
    } else if (this.form.controls.name.invalid || this.form.controls.code.invalid) {
      this.tab.set('profile');
    } else {
      this.tab.set('address');
    }
  }
}

interface DemoTab {
  readonly id: string;
  readonly label: string;
  readonly icon?: 'user' | 'shield-check' | 'map-pin' | 'building-2';
  readonly badge?: number | string;
  readonly error?: boolean;
  readonly disabled?: boolean;
  /** How many lines of text its panel has, so that the panels are not all the same height. */
  readonly lines: number;
}

const DEMO_TABS: readonly DemoTab[] = [
  { id: 'profile', label: 'Profile', icon: 'user', lines: 2 },
  { id: 'address', label: 'Address', icon: 'map-pin', error: true, lines: 6 },
  { id: 'access', label: 'Access', icon: 'shield-check', badge: 3, lines: 4 },
  { id: 'history', label: 'History', disabled: true, lines: 1 },
];

const MANY_TABS: readonly DemoTab[] = Array.from({ length: 10 }, (_, index) => ({ id: `tab-${index + 1}`, label: `A section called ${index + 1}`, lines: 1 }));

const node = (id: string, label: string, kind: NavNode['kind'], extra: Partial<NavNode> = {}): NavNode => ({ id, label, kind, ...extra });

/** What the shell draws for a person who may see Administration and Settings: the server's menu, then Logout, which the application adds. */
const MENU: readonly NavNode[] = [
  node('administration', 'Administration', 'module', {
    icon: 'building-2',
    children: [
      node('basic', 'Basic', 'section', {
        icon: 'layers',
        children: [
          node('companies', 'Companies', 'menu', { icon: 'building', route: '/administration/companies' }),
          node('branches', 'Branches', 'menu', { icon: 'map-pin', route: '/administration/branches' }),
          node('users', 'Users', 'menu', {
            icon: 'users',
            children: [
              node('user', 'User', 'page', { route: '/administration/users' }),
              node('access', 'User access', 'page', { route: '/administration/users/access' }),
            ],
          }),
        ],
      }),
      node('activity', 'Activity', 'section', {
        icon: 'clock',
        children: [node('log', 'Activity Log', 'menu', { icon: 'history', route: '/administration/activity-log' })],
      }),
      // A section the client has not defined yet: it opens onto its words.
      node('report', 'Report', 'section', { icon: 'table', placeholder: 'To be defined' }),
    ],
  }),
  node('settings', 'Settings', 'module', {
    icon: 'settings',
    children: [
      node('theme', 'Theme', 'menu', { icon: 'palette', route: '/settings/theme' }),
      node('typography', 'Typography', 'menu', { icon: 'type', route: '/settings/typography' }),
    ],
  }),
  node('logout', 'Logout', 'action', { icon: 'log-out' }),
];

/** Entries the library cannot draw as the server described them: an icon it has not got, none at all, and a menu that is only a heading. */
const AWKWARD: readonly NavNode[] = [
  node('awkward', 'From the server', 'module', {
    children: [
      node('unknown', 'An icon this build lacks', 'menu', { icon: 'a-newer-icon', route: '/awkward/unknown' }),
      node('none', 'No icon at all', 'menu', { route: '/awkward/none' }),
      node('known', 'An icon it has', 'menu', { icon: 'layers', route: '/awkward/known' }),
      node('long', 'An entry whose label is a great deal longer than the width of the menu can hold on one line', 'menu', {
        icon: 'file-question',
        route: '/awkward/long',
      }),
    ],
  }),
];

interface Place {
  readonly label: string;
  readonly route: string | null;
}

const PLACES: readonly Place[] = [
  { label: 'Companies', route: '/administration/companies' },
  { label: 'User access', route: '/administration/users/access' },
  { label: 'Activity Log', route: '/administration/activity-log' },
  { label: 'Typography', route: '/settings/typography' },
  { label: 'No page', route: null },
];

/**
 * The UI kit's "navigation" cards: every component of the shared library's navigation group in every variant and state. Owned by that group;
 * the page (ui-kit.html) only places it.
 *
 * The menu's links go to pages that are not built yet, and the kit is not the place to leave by clicking one. So a click on a link in
 * here is stopped on its way down and the demonstration moves its "current page" instead, which also shows the menu following it.
 */
@Component({
  selector: 'erp-kit-navigation',
  imports: [Breadcrumb, Button, Card, NavMenu, TABS, KitMade],
  templateUrl: './navigation-section.html',
  styleUrl: './navigation-section.scss',
  providers: [{ provide: PANELS_MADE, useFactory: () => signal(0) }],
})
export class KitNavigationSection {
  private readonly host = inject<ElementRef<HTMLElement>>(ElementRef);
  private readonly destroyRef = inject(DestroyRef);
  private readonly modals = inject(ModalService);
  protected readonly made = inject(PANELS_MADE);

  // --- tabs ---
  protected readonly demoTabs = DEMO_TABS;
  protected readonly manyTabs = MANY_TABS;
  protected readonly lineNumbers = (count: number): readonly number[] => Array.from({ length: count }, (_, index) => index + 1);
  protected readonly tab = signal<string | null>('profile');
  protected readonly tabsHeight = signal<TabsHeight>('tallest');
  protected readonly verticalTab = signal<string | null>('profile');
  protected readonly scrollingTab = signal<string | null>('tab-1');
  protected readonly lazyTab = signal<string | null>('one');
  protected readonly eager = signal(false);
  /** The tabs that have been shown for the first time, in order: the event a tab loads its data on. */
  protected readonly firstShown = signal<readonly string[]>([]);
  protected readonly modalResult = signal('Nothing opened yet.');

  protected readonly menu = MENU;
  protected readonly awkward = AWKWARD;
  protected readonly places = PLACES;

  /** The page the menus show as current: the one the demonstration is on. */
  protected readonly current = signal<string | null>('/administration/users/access');
  /** What the menus last reported. */
  protected readonly lastEvent = signal('Nothing pressed yet.');

  protected readonly short: readonly BreadcrumbItem[] = [{ label: 'Settings' }, { label: 'Theme', route: '/settings/theme' }];
  protected readonly full: readonly BreadcrumbItem[] = [
    { label: 'Administration' },
    { label: 'Basic' },
    { label: 'Users', route: '/administration/users' },
    { label: 'User access', route: '/administration/users/access' },
  ];
  protected readonly long: readonly BreadcrumbItem[] = [
    { label: 'Administration' },
    { label: 'Intercompany reconciliation and consolidation', route: '/administration/consolidation' },
    { label: 'A very long name for a statement of the northern region and its subsidiaries', route: '/administration/statements' },
    { label: 'Q3 2026 statement of the northern region and its subsidiaries, as adjusted' },
  ];
  protected readonly single: readonly BreadcrumbItem[] = [{ label: 'Dashboard', route: '/' }];

  constructor() {
    afterNextRender(() => {
      const element = this.host.nativeElement;
      element.addEventListener('click', this.keepHere, { capture: true });
      this.destroyRef.onDestroy(() => element.removeEventListener('click', this.keepHere, { capture: true }));
    });
  }

  protected shownFirst(id: string): void {
    this.firstShown.update((shown) => [...shown, id]);
  }

  protected openTabsModal(): void {
    const ref = this.modals.open<KitTabsModal, string>(KitTabsModal, {
      title: 'Edit company',
      description: 'A record with tabs asks for an extra large modal. Choose Address, then Profile: nothing moves. Save with the City empty.',
      mode: 'edit',
    });
    ref.closed.subscribe((result) => this.modalResult.set(result ? `Closed with "${result}".` : 'Dismissed, nothing saved.'));
  }

  protected onAction(node: NavNode): void {
    this.lastEvent.set(`Pressed the action "${node.label}".`);
  }

  protected go(place: Place): void {
    this.current.set(place.route);
  }

  /** A click on a link (with the mouse, or Enter on the keyboard) stays on this page. */
  private readonly keepHere = (event: MouseEvent): void => {
    const link = (event.target as Element | null)?.closest<HTMLAnchorElement>('a[href]');
    if (!link) {
      return;
    }

    event.preventDefault();
    event.stopPropagation();
    const route = new URL(link.href).pathname;
    if (link.closest('[data-demo-menu]')) {
      this.current.set(route);
    }
    this.lastEvent.set(`Followed the link "${link.textContent?.trim()}" to ${route}.`);
  };
}
