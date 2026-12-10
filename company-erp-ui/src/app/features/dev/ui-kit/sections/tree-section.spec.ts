import { TestBed } from '@angular/core/testing';
import { expectNoAxeViolations } from '../../../../../testing/axe';
import { KitTreeSection } from './tree-section';

describe('KitTreeSection', () => {
  async function settle() {
    for (let round = 0; round < 10; round++) {
      TestBed.tick();
      await Promise.resolve();
    }
  }

  async function render() {
    const fixture = TestBed.createComponent(KitTreeSection);
    fixture.detectChanges();
    await settle();
    const element = fixture.nativeElement as HTMLElement;
    const card = (heading: string) => [...element.querySelectorAll(':scope > erp-card')].find((candidate) => candidate.querySelector('.title')?.textContent?.trim() === heading) as HTMLElement;
    const button = (scope: ParentNode, name: string) => [...scope.querySelectorAll('button')].find((candidate) => candidate.textContent?.trim() === name) as HTMLButtonElement;
    const press = async (target: HTMLElement) => {
      target.click();
      fixture.detectChanges();
      await settle();
    };
    return { fixture, element, card, button, press };
  }

  it('has a card for the tree and one for each way the permission matrix is shown', async () => {
    const { element } = await render();

    expect([...element.querySelectorAll(':scope > erp-card')].map((card) => card.querySelector('.title')?.textContent?.trim())).toEqual([
      'Tree',
      'Permission matrix: what a role grants',
      'Permission matrix: reading, and what a person may do',
      'Permission matrix: in a narrow room, and its states',
    ]);
  });

  describe('the tree', () => {
    it('opens and closes everything from outside, with its own buttons', async () => {
      const { card, button, press } = await render();
      const first = card('Tree').querySelector('.case') as HTMLElement;
      const rows = () => first.querySelectorAll('[role="treeitem"]').length;
      const before = rows();

      await press(button(first, 'Expand all'));
      expect(rows()).toBeGreaterThan(before);

      await press(button(first, 'Collapse all'));
      expect(rows()).toBe(3);
    });

    it('says which node is chosen, and which was activated', async () => {
      const { card, press, fixture } = await render();
      const choosing = [...card('Tree').querySelectorAll('.case')].find((candidate) => candidate.querySelector('[aria-label="Departments, to choose from"]') !== null) as HTMLElement;
      const note = () => choosing.querySelector('.note')?.textContent?.replace(/\s+/g, ' ').trim();
      expect(note()).toBe('Chosen: Payables. Nothing activated yet.');

      const row = [...choosing.querySelectorAll<HTMLElement>('[role="treeitem"]')].find((candidate) => candidate.textContent?.includes('Receivables')) as HTMLElement;
      await press(row);
      row.dispatchEvent(new MouseEvent('dblclick', { bubbles: true }));
      fixture.detectChanges();
      await settle();

      expect(note()).toBe('Chosen: Receivables. Activated: Receivables.');
    });

    it('does not let a disabled node be chosen', async () => {
      const { card, press } = await render();
      const choosing = [...card('Tree').querySelectorAll('.case')].find((candidate) => candidate.querySelector('[aria-label="Departments, to choose from"]') !== null) as HTMLElement;
      const treasury = [...choosing.querySelectorAll<HTMLElement>('[role="treeitem"]')].find((candidate) => candidate.textContent?.includes('Treasury')) as HTMLElement;

      await press(treasury);

      expect(treasury.getAttribute('aria-disabled')).toBe('true');
      expect(choosing.querySelector('.note')?.textContent).toContain('Chosen: Payables.');
    });

    it('draws the words a screen gives a node, and the placeholders and the empty words of the states', async () => {
      const { card } = await render();

      expect(card('Tree').querySelector('.node__name')?.textContent).toBe('Northwind Traders');
      expect(card('Tree').textContent).toContain('42 people');
      expect(card('Tree').querySelector('[aria-busy="true"]')).not.toBeNull();
      expect(card('Tree').textContent).toContain('Nothing to show');
      expect(card('Tree').textContent).toContain('No departments yet. Add the first one.');
    });
  });

  describe('the permission matrix', () => {
    const matrix = (scope: ParentNode, name: string) => scope.querySelector(`[role="treegrid"][aria-label="${name}"]`) as HTMLElement;

    it('lists what would be saved, and the list is the minimal one', async () => {
      const { card } = await render();

      const codes = [...card('Permission matrix: what a role grants').querySelectorAll('.codes__item')].map((item) => item.textContent?.trim());
      expect(codes).toEqual([
        'administration.basic.companies: view',
        'administration.basic.companies.company: edit',
        'administration.basic.financial-management.financial-year: all',
        'settings.login-page.login-page: view',
      ]);
    });

    it('changes that list as boxes are ticked, and empties it with the button', async () => {
      const { card, button, press } = await render();
      const section = card('Permission matrix: what a role grants');
      const codes = () => [...section.querySelectorAll('.codes li')].map((item) => item.textContent?.trim());

      const box = section.querySelector('input[aria-label="View on Administration and everything under it"]') as HTMLInputElement;
      await press(box);
      // A view on the whole module covers the view on the menu, which is no longer a grant of its own.
      expect(codes()).toEqual([
        'administration: view',
        'administration.basic.companies.company: edit',
        'administration.basic.financial-management.financial-year: all',
        'settings.login-page.login-page: view',
      ]);

      await press(button(section, 'Untick everything'));
      expect(codes()).toEqual(['Nothing: a role with no grants gives nothing.']);
      expect(section.querySelectorAll('input[type="checkbox"]:checked')).toHaveLength(0);
    });

    it('shows a matrix that cannot be changed, flat, and the effective view with a word for each answer', async () => {
      const { card, button, press } = await render();
      const reading = card('Permission matrix: reading, and what a person may do');
      // The modules and sections are open to start; the pages are under their menus.
      await press(button(matrix(reading, 'What Ada Lovelace may do').closest('erp-permission-tree') as HTMLElement, 'Expand all'));

      expect(matrix(reading, 'Permissions of the System Administrator role').getAttribute('aria-readonly')).toBe('true');
      const effective = matrix(reading, 'What Ada Lovelace may do');
      expect(effective.getAttribute('aria-readonly')).toBe('true');
      expect(effective.querySelectorAll('input[type="checkbox"]')).toHaveLength(0);
      const words = [...effective.querySelectorAll('.word')].map((word) => word.textContent);
      expect(words).toContain('Allowed');
      expect(words).toContain('Not given');
      expect(words).toContain('Taken away');
    });

    it('shows a narrow room, a switched off row and a name that is far too long, and the two states', async () => {
      const { card, button, press } = await render();
      const states = card('Permission matrix: in a narrow room, and its states');
      await press(button(matrix(states, 'Permissions, with awkward rows').closest('erp-permission-tree') as HTMLElement, 'Expand all'));

      expect(states.querySelector('.frame--phone [role="treegrid"]')).not.toBeNull();
      expect(states.textContent).toContain('Switched off');
      expect(states.textContent).toContain('Permissions of a role, including the ones that only an administrator who holds every one of them may give to somebody else');
      expect(states.querySelector('[aria-busy="true"]')).not.toBeNull();
      expect(states.textContent).toContain('There are no permissions to show yet.');
    });
  });

  it('has no accessibility violations', async () => {
    const { element } = await render();

    await expectNoAxeViolations(element);
  });
});
