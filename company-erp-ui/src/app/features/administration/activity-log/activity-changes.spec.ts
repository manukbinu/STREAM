import { TestBed } from '@angular/core/testing';
import { expectNoAxeViolations } from '../../../../testing/axe';
import { activityDetail } from '../../../../testing/activity';
import { textOf } from '../../../../testing/dom';
import { ActivityChanges } from './activity-changes';
import type { ActivityDetail } from './activity-models';

const NORTHWIND = { companyId: 1, company: 'Northwind Traders', branchId: 11, branch: 'Head office', financialYearId: 41, financialYear: 'FY2026', financialPeriodId: 301, financialPeriod: 'December 2026' };

describe('ActivityChanges', () => {
  function render(entry: ActivityDetail) {
    const fixture = TestBed.createComponent(ActivityChanges);
    fixture.componentRef.setInput('entry', entry);
    fixture.detectChanges();
    const element = fixture.nativeElement as HTMLElement;
    return { fixture, element, viewers: () => [...element.querySelectorAll<HTMLElement>('erp-diff-viewer')] };
  }

  const rowsOf = (viewer: HTMLElement) => [...viewer.querySelectorAll<HTMLElement>('.row')].map((row) => textOf(row));

  it('shows the old and the new values of an update, named for the kind of record', () => {
    const { viewers } = render(activityDetail({ oldValues: { name: 'Northwind' }, newValues: { name: 'Northwind Traders' } }));

    expect(viewers()).toHaveLength(1);
    expect(viewers()[0].getAttribute('aria-label') ?? textOf(viewers()[0])).toContain('Northwind Traders');
    expect(rowsOf(viewers()[0])[0]).toContain('Name');
    expect(rowsOf(viewers()[0])[0]).toContain('Northwind');
  });

  it('says what the writer knew of an id: the words are where the number would be', () => {
    const { viewers } = render(
      activityDetail({
        activityType: 'ChangeUserRole',
        entity: 'User',
        oldValues: { roleId: 3 },
        newValues: { roleId: 5 },
        additionalMetadata: { label: 'Ada', labels: { record: 'Ada', values: { roleId: { '3': 'Viewer', '5': 'Accountant' } } } },
      }),
    );

    expect(textOf(viewers()[0])).toContain('Viewer (3)');
    expect(textOf(viewers()[0])).toContain('Accountant (5)');
  });

  it('shows a number as it is when the writer gave no words for it', () => {
    const { viewers } = render(activityDetail({ activityType: 'ChangeUserRole', oldValues: { roleId: 3 }, newValues: { roleId: 5 }, additionalMetadata: { label: 'Ada', labels: { record: 'Ada' } } }));

    expect(textOf(viewers()[0])).not.toContain('Accountant');
    expect(rowsOf(viewers()[0])[0]).toContain('3');
    expect(rowsOf(viewers()[0])[0]).toContain('5');
  });

  it('reads "from … to …" for a change of where the person works, with every part of the context, side by side', () => {
    const { viewers } = render(
      activityDetail({
        activityType: 'ChangeActiveBranch',
        entity: 'UserWorkingContext',
        oldValues: { companyId: 1, branchId: 11, financialPeriodId: 301 },
        newValues: { companyId: 1, branchId: 12, financialPeriodId: 301 },
        additionalMetadata: { old: NORTHWIND, new: { ...NORTHWIND, branchId: 12, branch: 'Dubai Marina' } },
      }),
    );

    expect(viewers()).toHaveLength(1);
    expect([...viewers()[0].querySelectorAll('.head span')].map((heading) => heading.textContent)).toEqual(['Property', 'From', 'To']);
    const rows = rowsOf(viewers()[0]);
    expect(rows).toHaveLength(4);
    expect(rows[0]).toContain('Company');
    expect(rows[0]).toContain('Unchanged');
    expect(rows[1]).toContain('Head office');
    expect(rows[1]).toContain('Dubai Marina');
    expect(rows[1]).toContain('Changed');
    expect(rows[3]).toContain('December 2026');
  });

  it('has nothing to come from for the first choice a person made', () => {
    const { viewers } = render(
      activityDetail({ activityType: 'ChangeActiveCompany', entity: 'UserWorkingContext', oldValues: null, newValues: { companyId: 1 }, additionalMetadata: { old: null, new: { ...NORTHWIND, branchId: null, branch: null, financialPeriodId: null, financialPeriod: null } } }),
    );

    const rows = rowsOf(viewers()[0]);
    expect(rows[0]).toContain('Northwind Traders');
    expect(rows[0]).toContain('Added');
  });

  it('falls back to the values when a change of context says nothing of where it went', () => {
    const { viewers } = render(activityDetail({ activityType: 'ChangeActiveBranch', oldValues: { branchId: 11 }, newValues: { branchId: 12 }, additionalMetadata: { label: 'x', labels: { record: 'x' } } }));

    expect(viewers()).toHaveLength(1);
    expect(textOf(viewers()[0])).toContain('#12');
  });

  describe('the reason', () => {
    it('is said first, with its label, for an entry that was written with one', () => {
      const { element } = render(activityDetail({ activityType: 'ReopenFinancialPeriod', additionalMetadata: { label: 'December 2026', reason: 'The auditors found a mistake.' } }));

      const reason = element.querySelector('.reason') as HTMLElement;
      expect(textOf(reason)).toBe('Reason The auditors found a mistake.');
      expect(reason.compareDocumentPosition(element.querySelector('erp-diff-viewer') as Element) & Node.DOCUMENT_POSITION_FOLLOWING).toBeTruthy();
    });

    it('is not there for an entry that has none', () => {
      const { element } = render(activityDetail());

      expect(element.querySelector('.reason')).toBeNull();
    });
  });

  it('says in words that nothing was recorded for an entry with no values', () => {
    const { viewers } = render(activityDetail({ activityType: 'Login', oldValues: null, newValues: null }));

    expect(textOf(viewers()[0])).toContain('No values were recorded.');
  });

  it('has nothing an accessibility check can fault', async () => {
    const { element } = render(activityDetail({ additionalMetadata: { label: 'x', reason: 'Because.' } }));

    await expectNoAxeViolations(element);
  });
});
