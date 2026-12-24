import { Component, signal } from '@angular/core';
import { TestBed } from '@angular/core/testing';
import { ApiError } from '@erp/core';
import { ModalService } from '@erp/ui';
import { of, throwError } from 'rxjs';
import { afterEach, beforeEach, vi } from 'vitest';
import { expectNoAxeViolations } from '../../../../testing/axe';
import { buttonByName, fieldByLabel, textOf, typeInto, wordsOf } from '../../../../testing/dom';
import type { ProposalTerms } from './proposal-models';
import { ProposalTermsList } from './proposal-terms';
import { ProposalsApi } from './proposals-api';

@Component({ imports: [ProposalTermsList], template: '<erp-proposal-terms [terms]="terms()" [editable]="editable()" (termsChange)="terms.set($event)" />' })
class Host {
  readonly terms = signal<readonly ProposalTerms[]>([
    { title: 'Warranty', body: 'Twelve months.' },
    { title: 'Returns', body: 'Within 14 days.' },
    { title: 'Law', body: 'Local law.' },
  ]);
  readonly editable = signal(true);
}

describe('ProposalTermsList', () => {
  const terms = vi.fn<ProposalsApi['terms']>();

  beforeEach(() => {
    terms.mockReset().mockReturnValue(of([{ id: 1, title: 'Warranty', body: 'Ours.' }, { id: 2, title: 'Packing', body: 'Seaworthy.' }]));
    TestBed.configureTestingModule({ providers: [{ provide: ProposalsApi, useValue: { terms } }] });
  });

  afterEach(() => {
    TestBed.inject(ModalService).closeAll();
    document.body.innerHTML = '';
  });

  function render(editable = true) {
    const fixture = TestBed.createComponent(Host);
    document.body.append(fixture.nativeElement);
    fixture.componentInstance.editable.set(editable);
    fixture.detectChanges();
    return { fixture, host: fixture.componentInstance, element: fixture.nativeElement as HTMLElement };
  }
  const titles = (host: Host) => host.terms().map((one) => one.title);
  const dialog = () => document.querySelector('[role="dialog"]') as HTMLElement;
  const opened = () => vi.waitFor(() => expect(dialog()?.querySelector('form')).toBeInstanceOf(HTMLFormElement));
  const act = async (element: HTMLElement, title: string, action: string) => {
    buttonByName(element, `More actions, ${title}`).click();
    await vi.waitFor(() => expect(document.querySelector('[role="menuitem"]')).not.toBeNull());
    ([...document.querySelectorAll<HTMLElement>('[role="menuitem"]')].find((entry) => textOf(entry).includes(action)) as HTMLElement).click();
  };

  it('shows them in the order the customer reads them, and nothing to change where they are only looked at', async () => {
    const { element } = render(false);

    expect([...element.querySelectorAll('tbody tr')].map((row) => wordsOf(row))).toEqual(['1. Warranty Twelve months.', '2. Returns Within 14 days.', '3. Law Local law.']);
    expect(element.querySelector('button')).toBeNull();
    await expectNoAxeViolations(element);
  });

  it('moves one up or down, and takes one out', async () => {
    const { fixture, host, element } = render();

    await act(element, 'Law', 'Move up');
    expect(titles(host)).toEqual(['Warranty', 'Law', 'Returns']);
    fixture.detectChanges();
    await vi.waitFor(() => expect(document.querySelector('[role="menuitem"]')).toBeNull());
    await act(element, 'Warranty', 'Move down');
    expect(titles(host)).toEqual(['Law', 'Warranty', 'Returns']);
    fixture.detectChanges();
    await vi.waitFor(() => expect(document.querySelector('[role="menuitem"]')).toBeNull());
    await act(element, 'Law', 'Remove');
    expect(titles(host)).toEqual(['Warranty', 'Returns']);
  });

  it('takes a set in other words, or a new one', async () => {
    const { host, element } = render();

    buttonByName(element, 'Edit, Returns').click();
    await opened();
    typeInto(fieldByLabel(dialog(), 'Wording'), 'Within 7 days.');
    buttonByName(dialog(), 'Put in the proposal').click();
    await vi.waitFor(() => expect(host.terms()[1]).toEqual({ title: 'Returns', body: 'Within 7 days.' }));

    await vi.waitFor(() => expect(dialog()).toBeNull());
    buttonByName(element, 'Write new terms').click();
    await opened();
    buttonByName(dialog(), 'Put in the proposal').click();
    await vi.waitFor(() => expect(fieldByLabel(dialog(), 'Title').getAttribute('aria-invalid')).toBe('true'));
    typeInto(fieldByLabel(dialog(), 'Title'), 'Packing');
    typeInto(fieldByLabel(dialog(), 'Wording'), 'In crates.');
    buttonByName(dialog(), 'Put in the proposal').click();
    await vi.waitFor(() => expect(host.terms().at(-1)).toEqual({ title: 'Packing', body: 'In crates.' }));
  });

  it("adds the company's own, and offers none that is there already", async () => {
    const { host, element } = render();

    buttonByName(element, "Add your company's terms").click();
    await vi.waitFor(() => expect(dialog()?.querySelector('input[type="checkbox"]')).toBeInstanceOf(HTMLInputElement));
    expect(dialog().querySelectorAll('input[type="checkbox"]')).toHaveLength(1);
    await expectNoAxeViolations(dialog());
    (dialog().querySelector('input[type="checkbox"]') as HTMLInputElement).click();
    buttonByName(dialog(), 'Put in the proposal').click();

    await vi.waitFor(() => expect(host.terms().at(-1)).toEqual({ title: 'Packing', body: 'Seaworthy.' }));
  });

  it("says why the company's own could not be read, and tries again", async () => {
    terms.mockReturnValueOnce(throwError(() => new ApiError(503, 'service.unavailable', 'The service is not available.')));
    const { element } = render();

    buttonByName(element, "Add your company's terms").click();
    await vi.waitFor(() => expect(textOf(dialog())).toContain('The service is not available.'));
    buttonByName(dialog(), 'Try again').click();

    await vi.waitFor(() => expect(textOf(dialog())).toContain('Packing'));
  });
});
