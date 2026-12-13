import { signal } from '@angular/core';
import { TestBed, type ComponentFixture } from '@angular/core/testing';
import { ApiError, WorkingContextStore } from '@erp/core';
import { NotificationService, PERMISSION_CHECKER } from '@erp/ui';
import { of, throwError } from 'rxjs';
import { beforeEach, vi } from 'vitest';
import { expectNoAxeViolations } from '../../../../testing/axe';
import { buttonByName, fieldByLabel, headingText, textOf, typeInto } from '../../../../testing/dom';
import { chooseOption } from '../../../../testing/financial';
import { OPERATIONS_PERMISSIONS } from '../permissions';
import { RfqSettingsApi, type RfqSettings, type RoleChoice } from './rfq-settings-api';
import { RfqSettingsPage } from './rfq-settings-page';

const ROLES: readonly RoleChoice[] = [
  { id: 4, name: 'Buyers' },
  { id: 9, name: 'Operations managers' },
];

const DEFAULT_SUBJECT = 'Request for quotation {number}';
const DEFAULT_BODY = 'Dear Sir or Madam,\n\nPlease quote for the items in the attached sheet, under our request for quotation {number}.\n\nPlease send your reply {replyBy}, and mention {number} in it.\n\nThank you.';

const SETTINGS: RfqSettings = {
  approverRoleId: 4,
  approverRoleName: 'Buyers',
  enquirySubject: null,
  enquiryBody: null,
  defaultEnquirySubject: DEFAULT_SUBJECT,
  defaultEnquiryBody: DEFAULT_BODY,
  version: 7,
};

const OWN: RfqSettings = { ...SETTINGS, enquirySubject: 'Our enquiry {number}', enquiryBody: 'Please reply {replyBy}. Ref {number}.' };

describe('RfqSettingsPage', () => {
  const get = vi.fn<RfqSettingsApi['get']>();
  const roles = vi.fn<RfqSettingsApi['roles']>();
  const save = vi.fn<RfqSettingsApi['save']>();
  const success = vi.fn();
  const error = vi.fn();
  const companyId = signal<number | null>(1);
  let allowed: (code: string) => boolean = () => true;
  let current: ComponentFixture<RfqSettingsPage>;

  beforeEach(() => {
    allowed = () => true;
    companyId.set(1);
    get.mockReset().mockReturnValue(of(SETTINGS));
    roles.mockReset().mockReturnValue(of(ROLES));
    save.mockReset().mockImplementation((input) =>
      of({
        ...SETTINGS,
        approverRoleId: input.approverRoleId,
        approverRoleName: ROLES.find((role) => role.id === input.approverRoleId)?.name ?? null,
        enquirySubject: input.enquirySubject,
        enquiryBody: input.enquiryBody,
        version: input.version + 1,
      }),
    );
    success.mockReset();
    error.mockReset();
    TestBed.configureTestingModule({
      providers: [
        { provide: RfqSettingsApi, useValue: { get, roles, save } },
        { provide: PERMISSION_CHECKER, useValue: { can: (code: string) => allowed(code) } },
        { provide: NotificationService, useValue: { success, error } },
        { provide: WorkingContextStore, useValue: { selection: () => ({ companyId: companyId(), branchId: 5, yearId: null, periodId: null }), requestSelection: vi.fn() } },
      ],
    });
  });

  /** Lets what was just done be drawn. */
  async function settle() {
    current.detectChanges();
    await current.whenStable();
    current.detectChanges();
  }

  async function open() {
    const fixture = TestBed.createComponent(RfqSettingsPage);
    current = fixture;
    fixture.detectChanges();
    await fixture.whenStable();
    fixture.detectChanges();
    const element = fixture.nativeElement as HTMLElement;
    const trigger = () => element.querySelector('erp-select button[role="combobox"]') as HTMLButtonElement;
    return { fixture, element, trigger, page: fixture.componentInstance };
  }

  it('is the page of the RFQ settings, with one card that says who approves, and what that means', async () => {
    const { element } = await open();

    expect(headingText(element)).toBe('RFQ settings');
    expect(textOf(element)).toContain('Who approves RFQs');
    expect(textOf(element)).toContain('Everybody in this role is told when an RFQ needs approval, and any one of them can approve or return it.');
    expect(textOf(element)).toContain('Role that approves RFQs');
  });

  it('shows the role the company has chosen', async () => {
    const { trigger } = await open();

    expect(textOf(trigger())).toContain('Buyers');
  });

  it('offers the roles that are switched on, and no role at all', async () => {
    const { element, trigger } = await open();

    trigger().click();
    await vi.waitFor(() => expect(document.querySelectorAll('.cdk-overlay-container [role="option"]').length).toBeGreaterThan(0));

    expect([...document.querySelectorAll('.cdk-overlay-container [role="option"]')].map((option) => textOf(option))).toEqual(['No role chosen', 'Buyers', 'Operations managers']);
    expect(element).toBeTruthy();
  });

  it('says no role is chosen when none is', async () => {
    get.mockReturnValue(of({ ...SETTINGS, approverRoleId: null, approverRoleName: null, version: 0 }));
    const { element, trigger } = await open();

    expect(textOf(trigger())).toContain('No role chosen');
    expect(textOf(element)).not.toContain('switched off or gone');
  });

  it('saves the role as it is chosen, with the version it was read at, and says so', async () => {
    const { element } = await open();

    await chooseOption(element, 'Role that approves RFQs', 'Operations managers');

    await vi.waitFor(() => expect(success).toHaveBeenCalledWith('Setting saved.'));
    expect(save).toHaveBeenCalledWith({ approverRoleId: 9, enquirySubject: null, enquiryBody: null, version: 7 });
  });

  it('saves each choice with the version the one before it was given', async () => {
    const { element } = await open();

    await chooseOption(element, 'Role that approves RFQs', 'Operations managers');
    await vi.waitFor(() => expect(success).toHaveBeenCalledTimes(1));
    await chooseOption(element, 'Role that approves RFQs', 'No role chosen');
    await vi.waitFor(() => expect(success).toHaveBeenCalledTimes(2));

    expect(save.mock.calls[1][0]).toEqual({ approverRoleId: null, enquirySubject: null, enquiryBody: null, version: 8 });
  });

  it('says why a save was refused, and shows what is saved', async () => {
    save.mockReturnValue(throwError(() => new ApiError(409, 'conflict.stale_record', 'The record was changed by someone else.')));
    const { fixture, element, trigger } = await open();

    await chooseOption(element, 'Role that approves RFQs', 'Operations managers');
    await vi.waitFor(() => expect(get).toHaveBeenCalledTimes(2));
    fixture.detectChanges();

    expect(error).toHaveBeenCalledWith('The record was changed by someone else.');
    await vi.waitFor(() => expect(textOf(trigger())).toContain('Buyers'));
  });

  describe('a role that is no longer one that can be chosen', () => {
    beforeEach(() => get.mockReturnValue(of({ ...SETTINGS, approverRoleId: 12, approverRoleName: 'Old approvers', version: 3 })));

    it('says it is switched off or gone, and still shows it as what is saved', async () => {
      const { element, trigger } = await open();

      expect(textOf(element)).toContain('The saved role Old approvers is switched off or gone. Choose another.');
      expect(textOf(trigger())).toContain('Old approvers');
    });

    it('says so no more once another is chosen', async () => {
      const { fixture, element } = await open();
      get.mockReturnValue(of({ ...SETTINGS, approverRoleId: 9, approverRoleName: 'Operations managers', version: 4 }));

      await chooseOption(element, 'Role that approves RFQs', 'Operations managers');
      await vi.waitFor(() => expect(save).toHaveBeenCalledWith({ approverRoleId: 9, enquirySubject: null, enquiryBody: null, version: 3 }));
      fixture.detectChanges();

      await vi.waitFor(() => expect(textOf(element)).not.toContain('switched off or gone'));
    });
  });

  describe('the email to suppliers', () => {
    const subject = (element: HTMLElement) => fieldByLabel(element, 'Subject') as HTMLInputElement;
    const message = (element: HTMLElement) => fieldByLabel(element, 'Message') as HTMLTextAreaElement;
    const type = async (field: HTMLInputElement | HTMLTextAreaElement, value: string) => {
      typeInto(field, value);
      await settle();
    };
    /** Presses Save, and waits until it has been sent (the `times`-th time). */
    const saveText = async (element: HTMLElement, times = 1) => {
      buttonByName(element, 'Save').click();
      await vi.waitFor(() => expect(save).toHaveBeenCalledTimes(times));
      await settle();
    };

    it('is a second card, with the subject and the message, which name where the number and the day to reply by go', async () => {
      const { element } = await open();

      expect(textOf(element)).toContain('Email to suppliers');
      expect(textOf(element)).toContain('The words of the enquiry that goes to each supplier.');
      expect(textOf(element)).toContain('Must contain {number}, where the RFQ number goes');
      expect(textOf(element)).toContain('May contain {number} and {replyBy}');
      expect(textOf(element)).toContain('"as soon as possible" when none is set');
    });

    it('shows the standard words as the placeholders, and as a text of its own, while the company has none of its own', async () => {
      const { element } = await open();

      expect(subject(element).value).toBe('');
      expect(subject(element).placeholder).toBe(DEFAULT_SUBJECT);
      expect(message(element).value).toBe('');
      expect(message(element).placeholder).toBe(DEFAULT_BODY);
      expect(textOf(element)).toContain('The standard text');
      expect(element.querySelector('.standard-text')?.textContent).toBe(DEFAULT_SUBJECT);
      expect(element.querySelectorAll('.standard-text')[1].textContent).toBe(DEFAULT_BODY);
      expect(textOf(element)).toContain('This company uses the standard text.');
    });

    it('shows the company\'s own words when it has them', async () => {
      get.mockReturnValue(of(OWN));
      const { element } = await open();

      expect(subject(element).value).toBe('Our enquiry {number}');
      expect(message(element).value).toBe('Please reply {replyBy}. Ref {number}.');
      expect(textOf(element)).toContain('This company uses its own words.');
    });

    it('has nothing to save until something is typed, and then says so', async () => {
      const { page, element } = await open();
      expect(buttonByName(element, 'Save').disabled).toBe(true);
      expect(page.hasUnsavedChanges()).toBe(false);

      await type(subject(element), 'Enquiry {number}');

      expect(buttonByName(element, 'Save').disabled).toBe(false);
      expect(buttonByName(element, 'Discard changes').disabled).toBe(false);
      expect(textOf(element)).toContain('You have changes that are not saved yet.');
      expect(page.hasUnsavedChanges()).toBe(true);
    });

    it('saves the words with the role as it is saved and the version it was read at, and says so', async () => {
      const { page, element } = await open();
      await type(subject(element), ' Enquiry {number} ');
      await type(message(element), 'Please reply {replyBy}.');

      await saveText(element);

      expect(save).toHaveBeenCalledWith({ approverRoleId: 4, enquirySubject: 'Enquiry {number}', enquiryBody: 'Please reply {replyBy}.', version: 7 });
      await vi.waitFor(() => expect(success).toHaveBeenCalledWith('The text of the email to suppliers is saved.'));
      expect(page.hasUnsavedChanges()).toBe(false);
      expect(textOf(element)).toContain('This company uses its own words.');
    });

    it('saves a box left empty as the standard text', async () => {
      get.mockReturnValue(of(OWN));
      const { element } = await open();
      await type(subject(element), '   ');

      await saveText(element);

      expect(save).toHaveBeenCalledWith({ approverRoleId: 4, enquirySubject: null, enquiryBody: 'Please reply {replyBy}. Ref {number}.', version: 7 });
    });

    it('says the subject must hold the number, beside it, and sends nothing; the number may be written in any case', async () => {
      const { element } = await open();
      await type(subject(element), 'An enquiry');

      buttonByName(element, 'Save').click();
      await settle();

      expect(textOf(element)).toContain('The subject must contain {number}, where the RFQ number goes.');
      expect(save).not.toHaveBeenCalled();

      await type(subject(element), 'An enquiry {NUMBER}');
      await saveText(element);
      expect(save).toHaveBeenCalledWith(expect.objectContaining({ enquirySubject: 'An enquiry {NUMBER}' }));
    });

    it('limits what can be typed to what the server takes', async () => {
      const { element } = await open();

      expect(subject(element).maxLength).toBe(300);
      expect(message(element).maxLength).toBe(10000);
    });

    it('does not save the words that were typed and not saved when the role is chosen, and keeps them', async () => {
      const { element } = await open();
      await type(subject(element), 'Not saved {number}');

      await chooseOption(element, 'Role that approves RFQs', 'Operations managers');
      await vi.waitFor(() => expect(save).toHaveBeenCalled());

      expect(save).toHaveBeenCalledWith({ approverRoleId: 9, enquirySubject: null, enquiryBody: null, version: 7 });
      expect(subject(element).value).toBe('Not saved {number}');
      expect(textOf(element)).toContain('You have changes that are not saved yet.');
    });

    it('saves the role that is saved with the words, and the words that are saved with the role', async () => {
      const { element } = await open();
      await type(subject(element), 'Enquiry {number}');
      await saveText(element);
      await vi.waitFor(() => expect(success).toHaveBeenCalledTimes(1));

      await chooseOption(element, 'Role that approves RFQs', 'Operations managers');
      await vi.waitFor(() => expect(save).toHaveBeenCalledTimes(2));

      expect(save.mock.calls[1][0]).toEqual({ approverRoleId: 9, enquirySubject: 'Enquiry {number}', enquiryBody: null, version: 8 });
    });

    it('puts both boxes empty for the standard text, and saves nothing until the person saves', async () => {
      get.mockReturnValue(of(OWN));
      const { element, page } = await open();

      buttonByName(element, 'Use the standard text').click();
      await settle();

      expect(subject(element).value).toBe('');
      expect(message(element).value).toBe('');
      expect(save).not.toHaveBeenCalled();
      expect(page.hasUnsavedChanges()).toBe(true);

      await saveText(element);
      expect(save).toHaveBeenCalledWith({ approverRoleId: 4, enquirySubject: null, enquiryBody: null, version: 7 });
    });

    it('has no standard text to go back to while both boxes are empty', async () => {
      const { element } = await open();

      expect(buttonByName(element, 'Use the standard text').disabled).toBe(true);

      await type(message(element), 'Something');
      expect(buttonByName(element, 'Use the standard text').disabled).toBe(false);
    });

    it('goes back to the words that are saved when the changes are discarded', async () => {
      get.mockReturnValue(of(OWN));
      const { element, page } = await open();
      await type(subject(element), 'Changed {number}');

      buttonByName(element, 'Discard changes').click();
      await settle();

      expect(subject(element).value).toBe('Our enquiry {number}');
      expect(page.hasUnsavedChanges()).toBe(false);
    });

    it('places what the server says about a box beside it, and the rest in an alert, and keeps what was typed', async () => {
      save.mockReturnValue(throwError(() => new ApiError(400, 'validation', 'Check the form.', { enquirySubject: ['The subject is one line.'], other: ['Something else is wrong.'] })));
      const { element, page } = await open();
      await type(subject(element), 'Enquiry {number}');

      await saveText(element);
      await vi.waitFor(() => expect(textOf(element)).toContain('The subject is one line.'));

      expect(textOf(element)).toContain('The text was not saved');
      expect(textOf(element)).toContain('Something else is wrong.');
      expect(subject(element).value).toBe('Enquiry {number}');
      expect(page.hasUnsavedChanges()).toBe(true);
    });

    it('says why in words when the server refuses for another reason', async () => {
      save.mockReturnValue(throwError(() => new ApiError(500, 'internal_error', 'Something went wrong on our side.')));
      const { element } = await open();
      await type(subject(element), 'Enquiry {number}');

      await saveText(element);

      await vi.waitFor(() => expect(textOf(element)).toContain('Something went wrong on our side.'));
      expect(textOf(element)).toContain('The text was not saved');
    });

    it('shows what is saved now, and keeps the words as they were typed, when somebody saved the settings meanwhile', async () => {
      save.mockReturnValue(throwError(() => new ApiError(409, 'conflict.stale_record', 'The record was changed by someone else.')));
      const { element } = await open();
      await type(subject(element), 'Enquiry {number}');
      get.mockReturnValue(of({ ...SETTINGS, approverRoleId: 9, approverRoleName: 'Operations managers', version: 11 }));

      await saveText(element);
      await vi.waitFor(() => expect(get).toHaveBeenCalledTimes(2));

      expect(error).toHaveBeenCalledWith('The record was changed by someone else.');
      expect(subject(element).value).toBe('Enquiry {number}');
      await settle();

      // The words are saved again, now with the role and the version that are saved.
      save.mockImplementation((input) => of({ ...SETTINGS, enquirySubject: input.enquirySubject, version: input.version + 1 }));
      await saveText(element, 2);
      expect(save).toHaveBeenLastCalledWith({ approverRoleId: 9, enquirySubject: 'Enquiry {number}', enquiryBody: null, version: 11 });
    });

    it('keeps the words that were typed when saving the role failed', async () => {
      save.mockReturnValue(throwError(() => new ApiError(409, 'conflict.stale_record', 'The record was changed by someone else.')));
      const { element } = await open();
      await type(subject(element), 'Typed {number}');

      await chooseOption(element, 'Role that approves RFQs', 'Operations managers');
      await vi.waitFor(() => expect(get).toHaveBeenCalledTimes(2));

      expect(subject(element).value).toBe('Typed {number}');
    });

    it('is read only, with nothing to press, for a person who may not edit', async () => {
      allowed = (code) => code === OPERATIONS_PERMISSIONS.rfqSettings.view;
      get.mockReturnValue(of(OWN));
      const { element } = await open();

      // A box that cannot be changed is the words, flat: there is nothing to type into.
      expect(element.querySelector('textarea')).toBeNull();
      expect(textOf(element)).toContain('Our enquiry {number}');
      expect(textOf(element)).toContain('Please reply {replyBy}. Ref {number}.');
      expect([...element.querySelectorAll('button')].some((button) => ['Save', 'Discard changes', 'Use the standard text'].includes(textOf(button)))).toBe(false);
    });

    it('has no accessibility violations: with its own words, with changes, and with what went wrong', async () => {
      get.mockReturnValue(of(OWN));
      save.mockReturnValue(throwError(() => new ApiError(400, 'validation', 'Check the form.', { enquirySubject: ['The subject is one line.'] })));
      const { element } = await open();
      await expectNoAxeViolations(element);

      await type(subject(element), 'Enquiry {number}');
      await expectNoAxeViolations(element);

      await saveText(element);
      await vi.waitFor(() => expect(textOf(element)).toContain('The subject is one line.'));
      await expectNoAxeViolations(element);
    });
  });

  it('can only be looked at by a person who may not edit it', async () => {
    allowed = (code) => code === OPERATIONS_PERMISSIONS.rfqSettings.view;
    const { element, trigger } = await open();

    expect(textOf(element)).toContain('You can look at these settings. You may not change them.');
    expect(textOf(trigger())).toContain('Buyers');
    expect(trigger().getAttribute('aria-readonly')).toBe('true');
    trigger().click();
    expect(document.querySelectorAll('.cdk-overlay-container [role="option"]').length).toBe(0);
    expect(save).not.toHaveBeenCalled();
  });

  it('says why the settings could not be loaded, and tries again', async () => {
    get.mockReturnValueOnce(throwError(() => new ApiError(500, 'internal_error', 'Something went wrong on our side.')));
    const { fixture, element } = await open();

    expect(textOf(element)).toContain('The settings could not be loaded');
    expect(textOf(element)).toContain('Something went wrong on our side.');
    ([...element.querySelectorAll('button')].find((button) => textOf(button) === 'Try again') as HTMLButtonElement).click();
    fixture.detectChanges();

    await vi.waitFor(() => expect(textOf(element)).toContain('Buyers'));
  });

  it('asks for a company before it shows a choice that belongs to one', async () => {
    companyId.set(null);
    const { element } = await open();

    expect(textOf(element)).toContain('Choose a company first');
    expect(get).not.toHaveBeenCalled();
  });

  it('has no accessibility violations', async () => {
    const { element } = await open();

    await expectNoAxeViolations(element);
  });
});
