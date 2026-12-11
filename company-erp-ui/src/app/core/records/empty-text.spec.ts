import { Injector, runInInjectionContext } from '@angular/core';
import { TestBed } from '@angular/core/testing';
import { PERMISSION_CHECKER } from '@erp/ui';
import { injectEmptyText } from './empty-text';

describe('injectEmptyText', () => {
  function textFor(held: readonly string[]) {
    TestBed.configureTestingModule({ providers: [{ provide: PERMISSION_CHECKER, useValue: { can: (code: string) => held.includes(code) } }] });
    return runInInjectionContext(TestBed.inject(Injector), () => injectEmptyText('x.create'));
  }

  it('tells a person who may add to add one', () => {
    expect(textFor(['x.create'])('Add the first company.')).toBe('Add the first company.');
  });

  it('does not tell a person who may not, and says what it means that there are none', () => {
    const text = textFor([]);

    expect(text('Add the first company.')).toBe('There is nothing to show here.');
    expect(text('Add the first company.', 'No company is in your scope yet.')).toBe('No company is in your scope yet.');
  });
});
