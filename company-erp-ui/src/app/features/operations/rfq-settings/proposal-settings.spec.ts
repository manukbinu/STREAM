import { TestBed } from '@angular/core/testing';
import { ApiError } from '@erp/core';
import { vi } from 'vitest';
import { expectNoAxeViolations } from '../../../../testing/axe';
import { buttonByName, fieldByLabel, textOf, typeInto } from '../../../../testing/dom';
import { ProposalSettingsCard } from './proposal-settings';
import type { ProposalSettings, ProposalSettingsInput } from './rfq-settings-api';

const SAVED: ProposalSettings = { vatPercent: 5, subject: null, body: null, defaultSubject: 'Proposal {number} for {yourRfq}', defaultBody: 'Dear {contact},' };

describe('ProposalSettingsCard', () => {
  function render(saved = SAVED, canEdit = true) {
    const persist = vi.fn<(settings: ProposalSettingsInput) => Promise<ProposalSettings | null>>();
    const fixture = TestBed.createComponent(ProposalSettingsCard);
    fixture.componentRef.setInput('saved', saved);
    fixture.componentRef.setInput('canEdit', canEdit);
    fixture.componentRef.setInput('persist', persist);
    fixture.detectChanges();
    const element = fixture.nativeElement as HTMLElement;
    const type = (label: string, text: string) => {
      typeInto(fieldByLabel(element, label), text);
      fixture.detectChanges();
    };
    const save = async () => {
      (element.querySelector('form') as HTMLFormElement).dispatchEvent(new Event('submit'));
      await fixture.whenStable();
    };
    return { fixture, card: fixture.componentInstance, element, persist, type, save };
  }

  it('shows what is saved, with the standard text beside it', async () => {
    const { element, card } = render();

    expect(fieldByLabel(element, 'VAT (%)').value).toBe('5');
    expect(fieldByLabel(element, 'Subject of the mail').placeholder).toBe(SAVED.defaultSubject);
    expect(card.dirty()).toBe(false);
    expect(buttonByName(element, 'Save proposal settings').disabled).toBe(true);
    await expectNoAxeViolations(element);
  });

  it('saves the VAT and the words; an empty box is no VAT, or the standard text', async () => {
    const { card, persist, type, save } = render();
    persist.mockResolvedValue({ ...SAVED, vatPercent: null, subject: 'Our offer {number}' });

    type('VAT (%)', '');
    type('Subject of the mail', ' Our offer {number} ');
    expect(card.dirty()).toBe(true);
    await save();

    expect(persist).toHaveBeenCalledExactlyOnceWith({ vatPercent: null, subject: 'Our offer {number}', body: null });
    expect(card.dirty()).toBe(false);
  });

  it('sends nothing without the place for the number, or with a VAT that is none', async () => {
    const { element, persist, type, save } = render();

    type('Subject of the mail', 'Our offer');
    type('VAT (%)', '120');
    await save();

    expect(persist).not.toHaveBeenCalled();
    expect(textOf(element)).toContain('The subject must contain {number}');
  });

  it('says a refusal beside its field, and keeps what was typed when somebody else saved meanwhile', async () => {
    const { fixture, element, persist, type, save } = render();
    persist.mockRejectedValueOnce(new ApiError(400, 'validation.failed', 'Not valid.', { 'proposals.body': ['The message is too long.'] })).mockResolvedValueOnce(null);

    type('Message of the mail', 'Dear {contact}');
    await save();
    expect(textOf(element)).toContain('The message is too long.');

    await save();
    fixture.componentRef.setInput('saved', { ...SAVED, vatPercent: 7 });
    fixture.detectChanges();
    expect(fieldByLabel(element, 'Message of the mail').value).toBe('Dear {contact}');
  });

  it('goes back to what is saved, and is only read without the right', () => {
    const { fixture, element, type } = render();
    type('VAT (%)', '7');
    buttonByName(element, 'Discard changes').click();
    fixture.detectChanges();
    expect(fieldByLabel(element, 'VAT (%)').value).toBe('5');

    expect(render(SAVED, false).element.querySelector('button[type="submit"]')).toBeNull();
  });
});
