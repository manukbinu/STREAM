import { Component, signal } from '@angular/core';
import { TestBed } from '@angular/core/testing';
import { InitialsPipe, initials } from './initials';

describe('initials', () => {
  it.each([
    ['Ada Lovelace', 'AL'],
    ['ada lovelace', 'AL'],
    ['Ada Augusta King', 'AK'],
    ['Jean-Luc Picard', 'JP'],
    ['Mary Jane van der Berg', 'MB'],
  ])('takes the first letter of the first and of the last name: "%s" is %s', (name, expected) => {
    expect(initials(name)).toBe(expected);
  });

  it.each([
    ['Admin', 'AD'],
    ['admin', 'AD'],
    ['Cher', 'CH'],
    ['José', 'JO'],
    ["O'Brien", 'OB'],
    ['A', 'A'],
    ['x', 'X'],
  ])('takes the first two letters of a single name: "%s" is %s', (name, expected) => {
    expect(initials(name)).toBe(expected);
  });

  it.each([
    ['  Ada Lovelace  ', 'AL'],
    ['Ada     Lovelace', 'AL'],
    ['\tAda\nLovelace\n', 'AL'],
    [' Ada Lovelace', 'AL'],
    ['  Ada  ', 'AD'],
  ])('ignores spaces before, after and between the names: %j is %s', (name, expected) => {
    expect(initials(name)).toBe(expected);
  });

  it.each([
    [''],
    ['   '],
    ['\n\t'],
    ['-'],
    ['...'],
    ['& @ #'],
    ['😀'],
    [null],
    [undefined],
  ])('is "?" when there is no letter to take: %j', (name) => {
    expect(initials(name)).toBe('?');
  });

  it.each([
    ['(Admin) User', 'AU'],
    ['Smith & Sons', 'SS'],
    ['😀 Ada', 'AD'],
    ['Ada 😀 Lovelace', 'AL'],
    ['Dr. Ada Lovelace', 'DL'],
    ['"Ada" Lovelace', 'AL'],
  ])('passes over punctuation, symbols and emoji: "%s" is %s', (name, expected) => {
    expect(initials(name)).toBe(expected);
  });

  it.each([
    ['Émile Zola', 'ÉZ'],
    ['élan', 'ÉL'],
    ['Ñandú Pérez', 'ÑP'],
    ['Øystein Åse', 'ØÅ'],
    ['山田 太郎', '山太'],
    ['山田', '山田'],
    ['Ευριπίδης Ηλίας', 'ΕΗ'],
    ['Иван Петров', 'ИП'],
    ['أحمد علي', 'أع'],
  ])('works for letters of any script: "%s" is %s', (name, expected) => {
    expect(initials(name)).toBe(expected);
  });

  it('keeps a letter with its accent together, whether the accent is part of the letter or follows it', () => {
    const decomposed = 'élan'; // é written as e and a combining accent

    expect(initials(decomposed).normalize('NFC')).toBe('ÉL');
    expect([...new Intl.Segmenter(undefined, { granularity: 'grapheme' }).segment(initials(decomposed))]).toHaveLength(2);
  });

  it('counts digits as letters', () => {
    expect(initials('Room 12')).toBe('R1');
    expect(initials('42')).toBe('42');
  });

  it('is never more than two letters, even where capitals are longer than the letter', () => {
    expect(initials('ßa')).toBe('SS');
    expect(initials('Ada Augusta Byron King of Lovelace')).toHaveLength(2);
    expect(initials('Ada Lovelace')).toBe(initials('ADA LOVELACE'));
  });

  it('writes capitals', () => {
    expect(initials('ada lovelace')).toBe('AL');
  });
});

describe('InitialsPipe', () => {
  @Component({ imports: [InitialsPipe], template: '<span>{{ name() | erpInitials }}</span>' })
  class Host {
    readonly name = signal<string | null | undefined>('Ada Lovelace');
  }

  it('is used as `erpInitials`, and follows the name', () => {
    const fixture = TestBed.createComponent(Host);
    fixture.detectChanges();
    const text = () => (fixture.nativeElement as HTMLElement).textContent;
    expect(text()).toBe('AL');

    fixture.componentInstance.name.set('Grace Hopper');
    fixture.detectChanges();
    expect(text()).toBe('GH');

    fixture.componentInstance.name.set(null);
    fixture.detectChanges();
    expect(text()).toBe('?');
  });
});
