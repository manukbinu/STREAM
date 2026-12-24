import { TestBed } from '@angular/core/testing';
import { expectNoAxeViolations } from '../../../../../testing/axe';
import { KitActivitySection } from './activity-section';

describe('KitActivitySection', () => {
  async function settle() {
    for (let round = 0; round < 10; round++) {
      TestBed.tick();
      await Promise.resolve();
    }
  }

  async function render() {
    const fixture = TestBed.createComponent(KitActivitySection);
    fixture.detectChanges();
    await settle();
    const element = fixture.nativeElement as HTMLElement;
    const text = (found: Element | null | undefined) => found?.textContent?.replace(/\s+/g, ' ').trim();
    const card = (heading: string) => [...element.querySelectorAll(':scope > erp-card')].find((candidate) => candidate.querySelector('.title')?.textContent?.trim() === heading) as HTMLElement;
    const button = (scope: ParentNode, name: string) => [...scope.querySelectorAll('button')].find((candidate) => (candidate.getAttribute('aria-label') ?? candidate.textContent?.trim()) === name) as HTMLButtonElement;
    const press = async (target: HTMLElement) => {
      target.click();
      fixture.detectChanges();
      await settle();
    };
    return { fixture, element, text, card, button, press };
  }

  it('has a card for each of the five things the stage added to the library', async () => {
    const { element } = await render();

    expect([...element.querySelectorAll(':scope > erp-card')].map((card) => card.querySelector('.title')?.textContent?.trim())).toEqual([
      'Date range picker',
      'Diff viewer',
      'Timeline',
      'Keyset paginator',
      'Disclosure',
    ]);
  });

  describe('the date range picker', () => {
    it('says what it holds as a quick choice is pressed, counting from the day the card says is today', async () => {
      const { card, button, press, text } = await render();
      const usual = card('Date range picker').querySelector('.case') as HTMLElement;
      expect(text(usual.querySelector('.note'))).toBe('The range is from 2026-12-01 to 2026-12-10.');

      await press(button(usual, 'Last 7 days'));
      expect(text(usual.querySelector('.note'))).toBe('The range is from 2026-12-04 to 2026-12-10.');

      await press(button(usual, 'Clear'));
      expect(text(usual.querySelector('.note'))).toBe('The range is from nothing to nothing.');
    });

    it('shows the range that is the wrong way round with the message a form shows after a failed Save', async () => {
      const { card, text } = await render();

      expect(text(card('Date range picker'))).toContain('The first day must not be after the last day.');
    });

    it('shows a read-only range in words, and a dash for none', async () => {
      const { card, text } = await render();

      expect(text(card('Date range picker'))).toContain('1 Jan to 31 Dec 2026');
      expect(card('Date range picker').querySelectorAll('.field[data-readonly]')).toHaveLength(2);
    });
  });

  describe('the diff viewer', () => {
    it('shows a person who was changed, with the names and the words the screen gave', async () => {
      const { card, text } = await render();
      const first = card('Diff viewer').querySelector('.group') as HTMLElement;

      expect(text(first)).toContain('Full name');
      expect(text(first)).toContain('Viewer (3)');
      expect(text(first)).toContain('Accountant (5)');
      expect(text(first)).toContain('Is active');
    });

    it('opens a long note and closes it again', async () => {
      const { card, button, press } = await render();
      const first = card('Diff viewer').querySelector('.group') as HTMLElement;
      const note = () => [...first.querySelectorAll('li.row')].find((row) => row.querySelector('.property')?.textContent?.trim() === 'Note')?.querySelector('.cell[data-side="after"] .value')?.textContent ?? '';
      const before = note();
      expect(before.endsWith('…')).toBe(true);

      await press(button(first, 'Show more of Note'));
      expect(note().length).toBeGreaterThan(before.length);
      expect(note().endsWith('Ask her.')).toBe(true);

      await press(button(first, 'Show less of Note'));
      expect(note()).toBe(before);
    });

    it('shows what did not change only when asked to', async () => {
      const { card, button, press } = await render();
      const toggled = [...card('Diff viewer').querySelectorAll('.case')].find((candidate) => candidate.textContent?.includes('What is the same is left out')) as HTMLElement;
      expect(toggled.querySelectorAll('li.row')).toHaveLength(1);

      await press(button(toggled, 'Show what did not change'));

      expect(toggled.querySelectorAll('li.row')).toHaveLength(3);
    });

    it('says nothing was recorded and nothing changed, and calls the two sides From and To for a comparison', async () => {
      const { card, text } = await render();

      expect(text(card('Diff viewer'))).toContain('No values were recorded.');
      expect(text(card('Diff viewer'))).toContain('Nothing changed.');
      const comparison = [...card('Diff viewer').querySelectorAll('.case')].find((candidate) => candidate.textContent?.includes('not a change')) as HTMLElement;
      expect([...comparison.querySelectorAll('.head span')].map((heading) => heading.textContent)).toEqual(['Property', 'From', 'To']);
    });
  });

  describe('the timeline', () => {
    it('shows the first four events, and the older ones when "Older" is pressed, until there are none to ask for', async () => {
      const { card, button, press } = await render();
      const history = card('Timeline').querySelector('.group') as HTMLElement;
      expect(history.querySelectorAll('.event')).toHaveLength(4);

      await press(button(history, 'Older'));
      expect(history.querySelectorAll('.event')).toHaveLength(6);
      expect(button(history, 'Older')).toBeUndefined();
    });

    it('draws what the screen gives under an event, and shows its changes when its button is pressed', async () => {
      const { card, button, press } = await render();
      const history = card('Timeline').querySelector('.group') as HTMLElement;
      expect(history.querySelector('erp-diff-viewer')).toBeNull();

      await press(history.querySelector('.detail button') as HTMLButtonElement);

      expect(history.querySelectorAll('erp-diff-viewer')).toHaveLength(1);
      expect(button(history, 'Hide changes')).toBeDefined();
    });

    it('says Today and Yesterday over the days, and counts Retry', async () => {
      const { card, press, text } = await render();
      expect([...(card('Timeline').querySelector('.group') as HTMLElement).querySelectorAll('.heading')].map((heading) => text(heading))).toEqual(['Today, 10 December 2026', 'Yesterday, 9 December 2026']);

      const failed = [...card('Timeline').querySelectorAll('.case')].find((candidate) => candidate.textContent?.includes('could not be loaded')) as HTMLElement;
      await press(failed.querySelector('erp-alert button') as HTMLButtonElement);
      expect(text(failed.querySelector('.note'))).toBe('Retry was pressed 1 times.');
    });
  });

  describe('the keyset paginator', () => {
    it('moves along as its buttons are pressed, and says where it is', async () => {
      const { card, button, press, text } = await render();
      const usual = card('Keyset paginator').querySelector('.group') as HTMLElement;
      expect(text(usual.querySelector('.note'))).toContain('a page in the middle');

      await press(button(usual, 'Older'));
      expect(text(usual.querySelector('.note'))).toContain('the last page');
      expect(button(usual, 'Older').disabled).toBe(true);

      await press(button(usual, 'Newest'));
      expect(text(usual.querySelector('.note'))).toContain('the newest page');
      expect(button(usual, 'Newer').disabled).toBe(true);
    });
  });

  describe('the disclosure', () => {
    it('shows one shut, one open, and one among other lines', async () => {
      const { card } = await render();

      expect([...card('Disclosure').querySelectorAll('details')].map((details) => details.open)).toEqual([false, true, false]);
      expect([...card('Disclosure').querySelectorAll('erp-disclosure')].map((each) => each.hasAttribute('data-plain'))).toEqual([false, false, true]);
    });
  });

  it('has no accessibility violations', async () => {
    const { element } = await render();

    await expectNoAxeViolations(element);
  });
});
