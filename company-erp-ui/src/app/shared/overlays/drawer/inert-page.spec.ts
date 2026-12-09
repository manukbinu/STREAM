import { afterEach, beforeEach } from 'vitest';
import { makePageInert } from './inert-page';

describe('makePageInert', () => {
  let page: HTMLElement;
  let layer: HTMLElement;
  /** What this test put in the page: it takes away that, and nothing else (the next test file may be using the rest). */
  let added: HTMLElement[] = [];

  const add = (tag: string, attributes: Record<string, string> = {}) => {
    const element = document.createElement(tag);
    for (const [name, value] of Object.entries(attributes)) {
      element.setAttribute(name, value);
    }
    document.body.append(element);
    added.push(element);
    return element;
  };

  beforeEach(() => {
    page = add('div', { id: 'page' });
    layer = add('div', { class: 'cdk-overlay-container' });
  });

  afterEach(() => {
    added.forEach((element) => element.remove());
    added = [];
  });

  it('makes everything in the page inert, and gives it back', () => {
    const second = add('main');

    const give = makePageInert(document, layer);

    expect(page.hasAttribute('inert')).toBe(true);
    expect(second.hasAttribute('inert')).toBe(true);

    give();

    expect(page.hasAttribute('inert')).toBe(false);
    expect(second.hasAttribute('inert')).toBe(false);
  });

  it('leaves the layer itself alone, because that is where what is in reach is', () => {
    makePageInert(document, layer);

    expect(layer.hasAttribute('inert')).toBe(false);
  });

  it('leaves alone what is not the page: scripts and styles, the live regions toasts are read from, and popovers', () => {
    const script = add('script');
    const style = add('style');
    const live = add('div', { 'aria-live': 'off' });
    const popover = add('div', { popover: 'manual' });

    makePageInert(document, layer);

    for (const element of [script, style, live, popover]) {
      expect(element.hasAttribute('inert')).toBe(false);
    }
  });

  it('keeps inert what was inert before and still is, and gives back what it changed only', () => {
    const already = add('section', { inert: '' });

    const give = makePageInert(document, layer);
    give();

    expect(already.hasAttribute('inert')).toBe(true);
    expect(page.hasAttribute('inert')).toBe(false);
  });

  it('gives the page back once: a second call changes nothing, even of what changed since', () => {
    const give = makePageInert(document, layer);
    give();
    page.setAttribute('inert', '');

    give();

    expect(page.hasAttribute('inert')).toBe(true);
  });

  it('works with no layer to keep', () => {
    const give = makePageInert(document, null);

    expect(layer.hasAttribute('inert')).toBe(true);
    give();
    expect(layer.hasAttribute('inert')).toBe(false);
  });
});
