import { TestBed } from '@angular/core/testing';
import { vi } from 'vitest';
import { expectNoAxeViolations } from '../../../../testing/axe';
import { textOf } from '../../../../testing/dom';
import { VersionChoice, versionsToLookAt, type VersionToLookAt } from './version-choice';

describe('VersionChoice', () => {
  function render(versions: readonly VersionToLookAt[] | undefined, shown = 1) {
    const fixture = TestBed.createComponent(VersionChoice);
    fixture.componentRef.setInput('versions', versions);
    fixture.componentRef.setInput('shown', shown);
    fixture.detectChanges();
    return { fixture, element: fixture.nativeElement as HTMLElement };
  }

  it('is not there while a record has one version, or the server knows none', () => {
    for (const versions of [undefined, [], [{ number: 0 }]]) {
      const { element } = render(versions, 0);
      expect(element.style.display).toBe('none');
      expect(element.querySelector('button')).toBeNull();
    }
  });

  it('asks for another one, and names the one that is shown until the window shows another', async () => {
    const { fixture, element } = render([{ number: 1, description: 'Not sent yet' }, { number: 0, description: 'Sent' }]);
    const chosen = vi.fn();
    fixture.componentInstance.chosen.subscribe(chosen);
    const box = () => element.querySelector('button') as HTMLButtonElement;
    expect(textOf(box())).toContain('Revision 1');
    await expectNoAxeViolations(element);

    box().click();
    await vi.waitFor(() => expect(document.querySelectorAll('[role="option"]')).toHaveLength(2));
    (document.querySelectorAll('[role="option"]')[1] as HTMLElement).click();
    fixture.detectChanges();

    expect(chosen).toHaveBeenCalledExactlyOnceWith(0);
    expect(textOf(box())).toContain('Revision 1');
    fixture.componentRef.setInput('shown', 0);
    fixture.detectChanges();
    expect(textOf(box())).toContain('Original');
    fixture.componentRef.setInput('busy', true);
    fixture.detectChanges();
    expect(box().disabled).toBe(true);
  });

  it('is told by when a version was settled', () => {
    const versions = versionsToLookAt([{ number: 1, settledAt: null, settledByName: null }, { number: 0, settledAt: '2026-12-22T09:41:00Z', settledByName: 'Ada' }], 'Approved');
    expect(versions[0]).toEqual({ number: 1, description: 'Not approved yet' });
    expect(versions[1].description).toMatch(/^Approved on 22 Dec 2026/);
    expect(versionsToLookAt(undefined, 'Approved')).toEqual([]);
  });
});
