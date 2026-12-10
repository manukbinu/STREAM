import { ICON_NAMES } from '@erp/ui';
import { entityLabel, presentActivity } from './activity-types';

/** Every kind the platform writes today (`ActivityTypes` in the server's contracts). */
const WRITTEN = [
  'Login', 'Logout', 'FailedLogin', 'Create', 'Update', 'Delete', 'Restore', 'ChangeUserRole', 'GrantPermission', 'RevokePermission', 'ChangeUserStatus', 'ChangePassword',
  'RequestPasswordReset', 'ResetPassword', 'ChangeUserAccess', 'ChangeActiveCompany', 'ChangeActiveBranch', 'ChangeActiveFinancialPeriod', 'OpenFinancialYear', 'CloseFinancialYear', 'LockFinancialYear',
  'ReopenFinancialYear', 'OpenFinancialPeriod', 'CloseFinancialPeriod', 'LockFinancialPeriod', 'ReopenFinancialPeriod', 'ChangeStatus', 'ModifyCompany', 'ModifyBranch', 'ModifyUser',
  'ModifySettings', 'SecurityAlert', 'SystemEvent',
];

describe('presentActivity', () => {
  it.each(WRITTEN)('says %s in words, with a drawing from the library and a tone', (type) => {
    const shown = presentActivity(type);

    expect(shown.label).toMatch(/^[A-Z][a-z]/);
    expect(shown.label).not.toMatch(/[a-z][A-Z]/);
    expect((ICON_NAMES as readonly string[]).includes(shown.icon)).toBe(true);
    expect(['neutral', 'success', 'warning', 'danger', 'info']).toContain(shown.tone);
  });

  it('writes the name of a kind as a sentence', () => {
    expect(presentActivity('ChangeActiveCompany').label).toBe('Change active company');
    expect(presentActivity('FailedLogin').label).toBe('Failed login');
    expect(presentActivity('ReopenFinancialPeriod').label).toBe('Reopen financial period');
  });

  it('gives the steps of the life cycle the drawings and tones of the statuses they lead to', () => {
    expect(presentActivity('OpenFinancialYear')).toMatchObject({ tone: 'success', icon: 'unlock' });
    expect(presentActivity('CloseFinancialPeriod')).toMatchObject({ tone: 'warning', icon: 'circle-check' });
    expect(presentActivity('LockFinancialYear')).toMatchObject({ tone: 'danger', icon: 'lock' });
    expect(presentActivity('ReopenFinancialPeriod')).toMatchObject({ tone: 'warning', icon: 'rotate-ccw' });
  });

  it('tells making, changing and deleting apart by drawing as well as by tone', () => {
    const icons = ['Create', 'Update', 'Delete'].map((type) => presentActivity(type).icon);

    expect(new Set(icons).size).toBe(3);
  });

  it('shows a kind it has never heard of as a neutral something that happened, in words', () => {
    expect(presentActivity('ApprovePurchaseOrder')).toEqual({ label: 'Approve purchase order', tone: 'neutral', icon: 'history' });
  });
});

describe('entityLabel', () => {
  it('writes the name of a class as words, and nothing for no record', () => {
    expect(entityLabel('FinancialYear')).toBe('Financial year');
    expect(entityLabel('User')).toBe('User');
    expect(entityLabel('UserWorkingContext')).toBe('User working context');
    expect(entityLabel(null)).toBe('');
    expect(entityLabel(undefined)).toBe('');
    expect(entityLabel('')).toBe('');
  });
});
