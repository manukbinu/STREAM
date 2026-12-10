import { Component, computed, signal } from '@angular/core';
import { Button, Card, PermissionTree, StatusBadge, Tree, TreeNodeCell, minimalGrants, PermissionIndex, type PermissionGrant } from '@erp/ui';
import { DEPARTMENTS, LONG_LABELS, awkwardCatalog, sampleCatalog, sampleEffective } from './tree-sample';

/** How many people a department has, for the template that draws them beside its name. */
const PEOPLE: Readonly<Record<string, number>> = { company: 42, finance: 14, payables: 6, receivables: 5, treasury: 3, procurement: 9, sourcing: 4, purchasing: 5, people: 7, branches: 18, dubai: 9, lagos: 5, pune: 4, archive: 0 };

/**
 * The UI kit's cards for what Stage 6 added to the library: the tree and the permission matrix. The page (ui-kit.html) only places it.
 *
 * Hover cannot be shown on a still page: point at a row, or a box, to see its tint. Press Tab to see where the keyboard goes: a tree is one stop,
 * the matrix is one stop, and the arrows do the rest. The matrices are real, made from a catalog shaped like the platform's own, and what the
 * first one would save is listed under it as you tick.
 */
@Component({
  selector: 'erp-kit-tree',
  imports: [Button, Card, PermissionTree, StatusBadge, Tree, TreeNodeCell],
  templateUrl: './tree-section.html',
  styleUrl: './tree-section.scss',
})
export class KitTreeSection {
  // --- the tree ---
  protected readonly departments = DEPARTMENTS;
  protected readonly longLabels = LONG_LABELS;
  protected readonly chosen = signal<string | null>('payables');
  protected readonly activated = signal('Nothing activated yet.');
  protected readonly people = (id: string): number => PEOPLE[id] ?? 0;

  protected readonly chosenName = computed(() => {
    const find = (nodes: typeof DEPARTMENTS, id: string | null): string | null => {
      for (const node of nodes) {
        if (node.id === id) {
          return node.label;
        }
        const inside = find(node.children ?? [], id);
        if (inside !== null) {
          return inside;
        }
      }
      return null;
    };
    return find(DEPARTMENTS, this.chosen()) ?? 'nothing';
  });

  // --- the permission matrix ---
  protected readonly catalog = sampleCatalog();
  protected readonly awkward = awkwardCatalog();
  protected readonly effective = sampleEffective(this.catalog);
  private readonly index = new PermissionIndex(this.catalog);

  /** What the first matrix holds: a view on a whole section, and a few things on single pages. */
  protected readonly grants = signal<readonly PermissionGrant[]>([
    { node: 'administration.basic.companies', action: 'view' },
    { node: 'administration.basic.companies.company', action: 'edit' },
    { node: 'administration.basic.financial-management.financial-year', action: 'all' },
    { node: 'settings.login-page.login-page', action: 'view' },
  ]);
  /** A role the platform relies on: everything, on both modules. */
  protected readonly systemGrants: readonly PermissionGrant[] = [
    { node: 'administration', action: 'all' },
    { node: 'settings', action: 'all' },
  ];
  /** The narrow matrix holds one grant: the Administration module, all of it. */
  protected readonly phoneGrants: readonly PermissionGrant[] = this.systemGrants.slice(0, 1);
  /** What would be saved: the list is always the minimal one. */
  protected readonly saved = computed(() => minimalGrants(this.index, this.grants()).map((grant) => `${grant.node}: ${grant.action}`));
  protected readonly reset = (): void => this.grants.set([]);
}
