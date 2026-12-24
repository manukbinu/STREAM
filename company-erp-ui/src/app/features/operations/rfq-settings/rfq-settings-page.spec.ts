import { signal } from '@angular/core';
import { TestBed, type ComponentFixture } from '@angular/core/testing';
import { ApiError, WorkingContextStore } from '@erp/core';
import { NotificationService, PERMISSION_CHECKER } from '@erp/ui';
import { of, throwError } from 'rxjs';
import { beforeEach, vi } from 'vitest';
import { expectNoAxeViolations } from '../../../../testing/axe';
import { buttonByName, fieldByLabel, headingText, textOf, typeInto } from '../../../../testing/dom';
import { chooseOption } from '../../../../testing/financial';
import { chipsOf, chooseMany, clearAll, optionsOf } from '../../../../testing/multi-select';
import { OPERATIONS_PERMISSIONS } from '../permissions';
import { RfqSettingsApi, type ReplyMailbox, type RfqSettings, type RoleChoice } from './rfq-settings-api';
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
  quotationRoles: [],
  version: 7,
};

const MAILBOX: ReplyMailbox = {
  isEnabled: true,
  address: 'quotes@example.test',
  isReading: false,
  lastReadAt: '2026-12-14T08:15:00Z',
  problem: null,
  problemSince: null,
  unfiledCount: 0,
  lastUnfiledAt: null,
};

/** The box with the roles that are told. */
const TOLD = 'Roles told when a supplier quotation arrives';

const OWN: RfqSettings = { ...SETTINGS, enquirySubject: 'Our enquiry {number}', enquiryBody: 'Please reply {replyBy}. Ref {number}.' };

describe('RfqSettingsPage', () => {
  const get = vi.fn<RfqSettingsApi['get']>();
  const roles = vi.fn<RfqSettingsApi['roles']>();
  const save = vi.fn<RfqSettingsApi['save']>();
  const success = vi.fn();
  const error = vi.fn();
  /** The roles that are told as the server has them, which a save that says nothing about them leaves. */
  let toldOnServer: readonly RoleChoice[] = [];
  const companyId = signal<number | null>(1);
  let allowed: (code: string) => boolean = () => true;
  let current: ComponentFixture<RfqSettingsPage>;

  beforeEach(() => {
    allowed = () => true;
    companyId.set(1);
    toldOnServer = [];
    get.mockReset().mockReturnValue(of(SETTINGS));
    roles.mockReset().mockReturnValue(of(ROLES));
    save.mockReset().mockImplementation((input) => {
      toldOnServer = input.quotationRoleIds?.map((id) => ({ id, name: ROLES.find((role) => role.id === id)?.name ?? 'Old buyers' })) ?? toldOnServer;
      return of({
        ...SETTINGS,
        approverRoleId: input.approverRoleId,
        approverRoleName: ROLES.find((role) => role.id === input.approverRoleId)?.name ?? null,
        enquirySubject: input.enquirySubject,
        enquiryBody: input.enquiryBody,
        quotationRoles: toldOnServer,
        version: input.version + 1,
      });
    });
    success.mockReset();
    error.mockReset();
    TestBed.configureTestingModule({
      providers: [
        { provide: RfqSettingsApi, useValue: { get, roles, save, mailbox: () => of(MAILBOX) } },
        { provide: PERMISSION_CHECKER, useValue: { can: (code: string) => allowed(code) } },
        { provide: NotificationService, useValue: { success, error, info: vi.fn() } },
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

  describe('who approves cost sheets', () => {
    const LABEL = 'Role that approves cost sheets';
    const WITH_COST_SHEETS: RfqSettings = { ...SETTINGS, costSheetApproverRoleId: 9, costSheetApproverRoleName: 'Operations managers' };
    /** The server's answer to a save: the choice of cost sheets stays as it is when nothing is said about it. */
    let approvesOnServer: number | null;

    beforeEach(() => {
      approvesOnServer = 9;
      get.mockReturnValue(of(WITH_COST_SHEETS));
      save.mockImplementation((input) => {
        approvesOnServer = input.costSheetApproverRoleId === undefined ? approvesOnServer : input.costSheetApproverRoleId || null;
        return of({
          ...WITH_COST_SHEETS,
          approverRoleId: input.approverRoleId,
          approverRoleName: ROLES.find((role) => role.id === input.approverRoleId)?.name ?? null,
          costSheetApproverRoleId: approvesOnServer,
          costSheetApproverRoleName: ROLES.find((role) => role.id === approvesOnServer)?.name ?? null,
          version: input.version + 1,
        });
      });
    });

    const box = (element: HTMLElement) => [...element.querySelectorAll('erp-select')].find((select) => textOf(select).startsWith(LABEL)) as HTMLElement;

    it('is a card of its own, which says what they also need', async () => {
      const { element } = await open();

      expect(textOf(element)).toContain('Everybody in this role is told when a cost sheet needs approval, and any one of them can approve or return it.');
      expect(textOf(box(element))).toContain('Operations managers');
      expect(textOf(box(element))).toContain('To open one they also need the right to see Cost Sheet, which shows costs and profit.');
      await expectNoAxeViolations(element);
    });

    it('is saved as it is chosen, and leaves who approves RFQs as it is', async () => {
      const { element } = await open();

      await chooseOption(element, LABEL, 'Buyers');

      await vi.waitFor(() => expect(success).toHaveBeenCalledWith('Setting saved.'));
      expect(save).toHaveBeenCalledExactlyOnceWith({ approverRoleId: 4, enquirySubject: null, enquiryBody: null, costSheetApproverRoleId: 4, version: 7 });
    });

    it('can be nobody', async () => {
      const { element } = await open();

      await chooseOption(element, LABEL, 'No role chosen');

      await vi.waitFor(() => expect(save).toHaveBeenCalledWith(expect.objectContaining({ costSheetApproverRoleId: 0 })));
      await settle();
      expect(textOf(box(element))).toContain('No role chosen');
    });

    it('is left out when who approves RFQs is saved, and stays', async () => {
      const { element } = await open();

      await chooseOption(element, 'Role that approves RFQs', 'Operations managers');
      await vi.waitFor(() => expect(success).toHaveBeenCalledOnce());
      await settle();

      expect(save.mock.calls[0][0]).toEqual({ approverRoleId: 9, enquirySubject: null, enquiryBody: null, version: 7 });
      expect(textOf(box(element))).toContain('Operations managers');
      await chooseOption(element, LABEL, 'Buyers');
      await vi.waitFor(() => expect(save).toHaveBeenLastCalledWith({ approverRoleId: 9, enquirySubject: null, enquiryBody: null, costSheetApproverRoleId: 4, version: 8 }));
    });

    it('says that the one that was chosen is switched off or gone, and still shows it', async () => {
      get.mockReturnValue(of({ ...WITH_COST_SHEETS, costSheetApproverRoleId: 12, costSheetApproverRoleName: 'Old approvers' }));
      const { element } = await open();

      expect(textOf(element)).toContain('The role that approves cost sheets is not available');
      expect(textOf(element)).toContain('The saved role Old approvers is switched off or gone. Choose another.');
      expect(textOf(box(element))).toContain('Old approvers');
    });

    it('is not asked where the server knows no cost sheets', async () => {
      get.mockReturnValue(of(SETTINGS));
      const { element } = await open();

      expect(textOf(element)).not.toContain('cost sheets');
    });
  });

  describe('the roles that are told of a supplier quotation', () => {
    const saveRoles = async (element: HTMLElement, times = 1) => {
      buttonByName(element, 'Save roles').click();
      await vi.waitFor(() => expect(save).toHaveBeenCalledTimes(times));
      await settle();
    };
    /** What the company has saved, told roles and all. */
    const having = (quotationRoles: readonly RoleChoice[], more: Partial<RfqSettings> = {}) => {
      toldOnServer = quotationRoles;
      get.mockReturnValue(of({ ...SETTINGS, quotationRoles, ...more }));
    };

    it('are chosen from the roles that are switched on, and it is said who of them is told and what they need', async () => {
      const { element } = await open();

      expect(textOf(element)).toContain('Supplier quotations');
      expect(await optionsOf(element, TOLD)).toEqual(['Buyers', 'Operations managers']);
      expect(textOf(element)).toContain('Everybody in these roles who works in the branch of the RFQ is told by the bell.');
      expect(textOf(element)).toContain('Whoever created the RFQ is always told that one has arrived.');
      expect(textOf(element)).toContain('To open the quotation they also need the right to see Supplier Quotation.');
      expect(textOf(element)).toContain('No role is chosen: only whoever created the RFQ is told.');
    });

    it('stand with the mailbox the quotations come from', async () => {
      const { element } = await open();
      await settle();

      expect(textOf(element)).toContain('Suppliers answer to quotes@example.test. It was last read on 14 Dec 2026');
    });

    it('are shown as they are saved, with nothing to save until one is ticked', async () => {
      having([ROLES[0]]);
      const { element, page } = await open();
      expect(chipsOf(element, TOLD)).toEqual(['Buyers']);
      expect(buttonByName(element, 'Save roles').disabled).toBe(true);
      expect(textOf(element)).not.toContain('nobody is told.');

      await chooseMany(element, TOLD, 'Operations managers');
      await settle();

      expect(chipsOf(element, TOLD)).toEqual(['Buyers', 'Operations managers']);
      expect(buttonByName(element, 'Save roles').disabled).toBe(false);
      expect(textOf(element)).toContain('You have changes that are not saved yet.');
      expect(page.hasUnsavedChanges()).toBe(true);
      expect(save).not.toHaveBeenCalled();
    });

    it('have nothing to save when one is ticked and taken away again', async () => {
      having([ROLES[0]]);
      const { element, page } = await open();
      await chooseMany(element, TOLD, 'Operations managers');
      await chooseMany(element, TOLD, 'Operations managers');
      await settle();

      expect(page.hasUnsavedChanges()).toBe(false);
      expect(buttonByName(element, 'Save roles').disabled).toBe(true);
    });

    it('are saved as the whole list, with the rest as it is saved and the version it was read at', async () => {
      having([ROLES[0]], { enquirySubject: 'Our enquiry {number}' });
      const { element, page } = await open();
      await chooseMany(element, TOLD, 'Operations managers');
      await settle();

      await saveRoles(element);

      expect(save).toHaveBeenCalledWith({ approverRoleId: 4, enquirySubject: 'Our enquiry {number}', enquiryBody: null, quotationRoleIds: [4, 9], version: 7 });
      expect(success).toHaveBeenCalledWith('The roles that are told of supplier quotations are saved.');
      expect(page.hasUnsavedChanges()).toBe(false);
      expect(chipsOf(element, TOLD)).toEqual(['Buyers', 'Operations managers']);
    });

    it('can be none: the empty list is saved, and it is said that nobody is told', async () => {
      having([ROLES[0]]);
      const { element } = await open();
      await clearAll(element, TOLD);
      await settle();

      await saveRoles(element);

      expect(save).toHaveBeenCalledWith(expect.objectContaining({ quotationRoleIds: [] }));
      expect(textOf(element)).toContain('No role is chosen: only whoever created the RFQ is told.');
    });

    it('are left out when something else is saved, and what is ticked and not saved stays ticked', async () => {
      having([ROLES[0]]);
      const { element, page } = await open();
      await chooseMany(element, TOLD, 'Operations managers');
      await settle();

      await chooseOption(element, 'Role that approves RFQs', 'Operations managers');
      await vi.waitFor(() => expect(save).toHaveBeenCalledTimes(1));
      typeInto(fieldByLabel(element, 'Subject'), 'Enquiry {number}');
      await settle();
      buttonByName(element, 'Save').click();
      await vi.waitFor(() => expect(save).toHaveBeenCalledTimes(2));
      await settle();

      expect(save.mock.calls.map(([input]) => 'quotationRoleIds' in input)).toEqual([false, false]);
      expect(chipsOf(element, TOLD)).toEqual(['Buyers', 'Operations managers']);
      expect(page.hasUnsavedChanges()).toBe(true);

      // Saved now, they go with what the other saves left.
      await saveRoles(element, 3);
      expect(save).toHaveBeenLastCalledWith({ approverRoleId: 9, enquirySubject: 'Enquiry {number}', enquiryBody: null, quotationRoleIds: [4, 9], version: 9 });
      expect(page.hasUnsavedChanges()).toBe(false);
    });

    it('keep one that is switched off or gone in sight, say that nobody is told through it, and let it be taken away', async () => {
      having([ROLES[0], { id: 12, name: 'Old buyers' }]);
      const { element } = await open();

      expect(textOf(element)).toContain('Old buyers: switched off or gone, so nobody is told through it.');
      expect(chipsOf(element, TOLD)).toEqual(['Buyers', 'Old buyers']);
      await expectNoAxeViolations(element);

      buttonByName(element, 'Remove Old buyers').click();
      await settle();
      await saveRoles(element);

      expect(save).toHaveBeenCalledWith(expect.objectContaining({ quotationRoleIds: [4] }));
      expect(textOf(element)).not.toContain('switched off or gone');
      expect(await optionsOf(element, TOLD)).toEqual(['Buyers', 'Operations managers']);
    });

    it('say beside the box what the server says about them, and in an alert what it says about something else', async () => {
      save.mockReturnValueOnce(throwError(() => new ApiError(400, 'rfq_settings.role_unavailable', 'Check the form.', { quotationRoleIds: ['One of these roles cannot be chosen.'] })));
      const { element, page } = await open();
      await chooseMany(element, TOLD, 'Buyers');
      await settle();

      await saveRoles(element);
      expect(textOf(element)).toContain('One of these roles cannot be chosen.');
      expect(page.hasUnsavedChanges()).toBe(true);
      expect(chipsOf(element, TOLD)).toEqual(['Buyers']);

      save.mockReturnValueOnce(throwError(() => new ApiError(400, 'rfq_settings.role_unavailable', 'Check the form.', { approverRoleId: ['This role cannot be chosen.'] })));
      await saveRoles(element, 2);
      expect(textOf(element)).toContain('The roles were not saved');
      expect(textOf(element)).toContain('This role cannot be chosen.');
      expect(textOf(element)).not.toContain('One of these roles cannot be chosen.');
      await expectNoAxeViolations(element);
    });

    it('stay ticked when somebody saved the settings meanwhile, and are saved against what is there now', async () => {
      const { element } = await open();
      await chooseMany(element, TOLD, 'Buyers');
      await settle();
      save.mockReturnValueOnce(throwError(() => new ApiError(409, 'conflict.stale_record', 'The record was changed by someone else.')));
      having([ROLES[1]], { approverRoleId: 9, approverRoleName: 'Operations managers', version: 11 });

      await saveRoles(element);
      await vi.waitFor(() => expect(get).toHaveBeenCalledTimes(2));
      await settle();
      expect(error).toHaveBeenCalledWith('The record was changed by someone else.');
      expect(chipsOf(element, TOLD)).toEqual(['Buyers']);

      await saveRoles(element, 2);
      expect(save).toHaveBeenLastCalledWith({ approverRoleId: 9, enquirySubject: null, enquiryBody: null, quotationRoleIds: [4], version: 11 });
    });

    it('follow what somebody else saved when they were not touched here', async () => {
      const { element, page } = await open();
      save.mockReturnValueOnce(throwError(() => new ApiError(409, 'conflict.stale_record', 'The record was changed by someone else.')));
      having([ROLES[1]], { enquirySubject: 'Their words {number}', version: 11 });

      await chooseOption(element, 'Role that approves RFQs', 'Operations managers');
      await vi.waitFor(() => expect(get).toHaveBeenCalledTimes(2));
      await settle();

      expect(chipsOf(element, TOLD)).toEqual(['Operations managers']);
      expect(fieldByLabel(element, 'Subject').value).toBe('Their words {number}');
      expect(page.hasUnsavedChanges()).toBe(false);
    });

    it('are read only for a person who may not edit', async () => {
      allowed = (code) => code === OPERATIONS_PERMISSIONS.rfqSettings.view;
      having([ROLES[0]]);
      const { element } = await open();

      expect(chipsOf(element, TOLD)).toEqual(['Buyers']);
      expect([...element.querySelectorAll('button')].some((button) => ['Save roles', 'Check now'].includes(textOf(button)) || (button.getAttribute('aria-label') ?? '').startsWith('Remove'))).toBe(false);
      await expectNoAxeViolations(element);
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
