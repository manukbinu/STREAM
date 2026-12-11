import { TestBed } from '@angular/core/testing';
import { CountryDirectory, EmirateDirectory } from '@erp/core';
import { ModalService } from '@erp/ui';
import { afterEach, beforeEach, vi } from 'vitest';
import { expectNoAxeViolations } from '../../../../testing/axe';
import { buttonByName, fieldByLabel, textOf, typeInto } from '../../../../testing/dom';
import { BankAccounts, withOneDefault } from './bank-accounts';
import type { BankAccount } from './supplier-models';

const account = (accountName: string, isDefault: boolean, id: number | null = null): BankAccount => ({
  id,
  accountName,
  accountNumber: '123456',
  iban: null,
  bankName: 'Example Bank',
  bankBranch: null,
  swiftCode: null,
  currencyCode: 'AED',
  countryCode: 'AE',
  emirateCode: null,
  bankAddress: null,
  isDefault,
});

const defaults = (accounts: readonly BankAccount[]) => accounts.map((each) => each.isDefault);

describe('withOneDefault', () => {
  it('makes the first account the default when none is', () => {
    expect(defaults(withOneDefault([account('A', false), account('B', false)]))).toEqual([true, false]);
  });

  it('keeps the one that already is', () => {
    expect(defaults(withOneDefault([account('A', false), account('B', true)]))).toEqual([false, true]);
  });

  it('moves it to the one just chosen', () => {
    expect(defaults(withOneDefault([account('A', true), account('B', false)], 1))).toEqual([false, true]);
  });

  it('has nothing to do when there are no accounts', () => {
    expect(withOneDefault([])).toEqual([]);
  });
});

describe('BankAccounts', () => {
  const dialog = () => document.querySelector('[role="dialog"]') as HTMLElement;
  const dialogIsOpen = () => vi.waitFor(() => expect(dialog()?.querySelector('form')).toBeTruthy());
  const field = (label: string) => fieldByLabel(dialog(), label);

  beforeEach(() => {
    TestBed.configureTestingModule({
      providers: [
        {
          provide: CountryDirectory,
          useValue: {
            options: () => [{ value: 'AE', label: 'United Arab Emirates' }],
            currencies: () => [{ value: 'AED', label: 'AED' }],
            currencyOf: (code: string | null) => (code === 'AE' ? 'AED' : ''),
          },
        },
        { provide: EmirateDirectory, useValue: { options: () => [{ value: 'AUH', label: 'Abu Dhabi' }] } },
      ],
    });
  });

  afterEach(() => TestBed.inject(ModalService).closeAll());

  function render(accounts: readonly BankAccount[] = [], editable = true) {
    const fixture = TestBed.createComponent(BankAccounts);
    fixture.componentRef.setInput('accounts', accounts);
    fixture.componentRef.setInput('editable', editable);
    const changed = vi.fn();
    fixture.componentInstance.accountsChange.subscribe(changed);
    fixture.detectChanges();
    return { element: fixture.nativeElement as HTMLElement, changed };
  }

  it('adds the first account as the default, in the currency of its country, with the IBAN tidied', async () => {
    const { element, changed } = render();

    buttonByName(element, 'Add bank account').click();
    await dialogIsOpen();
    typeInto(field('Account name'), ' Main account ');
    typeInto(field('Bank name'), 'Example Bank');
    typeInto(field('IBAN number'), 'ae07 0331 2345 6789 0123 456');
    typeInto(field('SWIFT code'), 'examaeaa');
    buttonByName(dialog(), 'Save').click();

    await vi.waitFor(() =>
      expect(changed).toHaveBeenCalledWith([
        {
          id: null,
          accountName: 'Main account',
          accountNumber: null,
          iban: 'AE070331234567890123456',
          bankName: 'Example Bank',
          bankBranch: null,
          swiftCode: 'EXAMAEAA',
          currencyCode: 'AED',
          countryCode: 'AE',
          emirateCode: null,
          bankAddress: null,
          isDefault: true,
        },
      ]),
    );
  });

  it('asks for the account number or the IBAN', async () => {
    const { element, changed } = render();

    buttonByName(element, 'Add bank account').click();
    await dialogIsOpen();
    typeInto(field('Account name'), 'Main');
    typeInto(field('Bank name'), 'Bank');
    buttonByName(dialog(), 'Save').click();

    await vi.waitFor(() => expect(textOf(dialog())).toContain('Enter the account number or the IBAN.'));
    expect(changed).not.toHaveBeenCalled();
  });

  it('says what is wrong with a mistyped IBAN or SWIFT code', async () => {
    const { element, changed } = render();

    buttonByName(element, 'Add bank account').click();
    await dialogIsOpen();
    typeInto(field('Account name'), 'Main');
    typeInto(field('Bank name'), 'Bank');
    // The check digits are one out.
    typeInto(field('IBAN number'), 'AE08 0331 2345 6789 0123 456');
    typeInto(field('SWIFT code'), 'ABC');
    buttonByName(dialog(), 'Save').click();

    await vi.waitFor(() => expect(textOf(dialog())).toContain('This IBAN is not right.'));
    expect(textOf(dialog())).toContain('A SWIFT code is 8 or 11 letters and digits.');
    expect(changed).not.toHaveBeenCalled();
  });

  it('moves the default to the account asked for', () => {
    const { element, changed } = render([account('First', true, 1), account('Second', false, 2)]);

    buttonByName(element, 'Make default, Second').click();

    expect(defaults(changed.mock.lastCall?.[0])).toEqual([false, true]);
  });

  it('hands the default on when the default account is removed', () => {
    const { element, changed } = render([account('First', true, 1), account('Second', false, 2)]);

    buttonByName(element, 'Remove, First').click();

    expect(changed.mock.lastCall?.[0]).toEqual([account('Second', true, 2)]);
  });

  it('offers nothing to change when it is only being looked at', () => {
    const { element } = render([account('First', true, 1)], false);

    expect(textOf(element)).toContain('First');
    expect(element.querySelectorAll('button')).toHaveLength(0);
  });

  it('has no accessibility violations', async () => {
    const { element } = render([account('First', true, 1), account('Second', false, 2)]);

    await expectNoAxeViolations(element);
  });
});
