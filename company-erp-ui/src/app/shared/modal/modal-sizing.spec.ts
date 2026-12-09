import { Component, signal } from '@angular/core';
import { TestBed } from '@angular/core/testing';
import { MODAL_SIZE_LIMITS, ModalSizing, modalSizeForWeight } from './modal-sizing';
import { ModalMinSize, ModalWeight } from './modal-directives';
import { firstField, firstFocusable, focusTargetWithin } from './modal-focus';

describe('modalSizeForWeight', () => {
  it.each([
    [0, 'sm'],
    [1, 'sm'],
    [MODAL_SIZE_LIMITS.sm, 'sm'],
    [MODAL_SIZE_LIMITS.sm + 1, 'md'],
    [MODAL_SIZE_LIMITS.md, 'md'],
    [MODAL_SIZE_LIMITS.md + 1, 'lg'],
    [MODAL_SIZE_LIMITS.lg, 'lg'],
    [MODAL_SIZE_LIMITS.lg + 1, 'xl'],
    [60, 'xl'],
  ] as const)('a content weight of %i is %s', (weight, size) => {
    expect(modalSizeForWeight(weight)).toBe(size);
  });

  it('follows the documented limits: 4 fields, 8 fields, 16 fields', () => {
    expect(MODAL_SIZE_LIMITS).toEqual({ sm: 4, md: 8, lg: 16 });
  });
});

describe('ModalSizing', () => {
  it('starts small and grows as content registers', () => {
    const sizing = new ModalSizing();
    expect(sizing.resolved()).toBe('sm');

    for (let field = 0; field < 6; field++) {
      sizing.register();
    }

    expect(sizing.weight()).toBe(6);
    expect(sizing.resolved()).toBe('md');
  });

  it('counts a tall control for what it weighs', () => {
    const sizing = new ModalSizing();
    sizing.register(1);
    sizing.register(1);
    sizing.register(1);
    expect(sizing.resolved()).toBe('sm');

    sizing.register(2);
    expect(sizing.weight()).toBe(5);
    expect(sizing.resolved()).toBe('md');
  });

  it('shrinks again when a field is taken away, until it is frozen', () => {
    const sizing = new ModalSizing();
    const removals = Array.from({ length: 9 }, () => sizing.register());
    expect(sizing.resolved()).toBe('lg');

    removals.forEach((remove) => remove());

    expect(sizing.weight()).toBe(0);
    expect(sizing.resolved()).toBe('sm');
  });

  it('is at least what the content requires, whatever it weighs', () => {
    const sizing = new ModalSizing();
    sizing.register();

    const release = sizing.requireAtLeast('xl');
    expect(sizing.resolved()).toBe('xl');

    release();
    expect(sizing.resolved()).toBe('sm');
  });

  it('takes the larger of the weight and the requirement', () => {
    const sizing = new ModalSizing();
    Array.from({ length: 12 }, () => sizing.register());
    sizing.requireAtLeast('md');

    expect(sizing.resolved()).toBe('lg');
  });

  describe('once frozen (after the first render)', () => {
    it('never changes again: a field that appears later, or a message that shows, does not make the modal jump', () => {
      const sizing = new ModalSizing();
      Array.from({ length: 3 }, () => sizing.register());
      sizing.freeze();

      Array.from({ length: 20 }, () => sizing.register());
      sizing.requireAtLeast('xl');

      expect(sizing.resolved()).toBe('sm');
    });

    it('does not shrink either', () => {
      const sizing = new ModalSizing();
      const removals = Array.from({ length: 9 }, () => sizing.register());
      sizing.freeze();

      removals.forEach((remove) => remove());

      expect(sizing.resolved()).toBe('lg');
    });

    it('freezing twice keeps the first decision', () => {
      const sizing = new ModalSizing();
      sizing.register(6);
      sizing.freeze();
      sizing.register(20);
      sizing.freeze();

      expect(sizing.resolved()).toBe('md');
    });
  });
});

describe('the sizing directives', () => {
  @Component({
    imports: [ModalWeight, ModalMinSize],
    template: `
      @if (shown()) {
        <div erpModalWeight></div>
        <div [erpModalWeight]="weight()"></div>
        <div erpModalWeight="not a number"></div>
      }
      @if (tabs()) {
        <div erpModalMinSize="xl"></div>
      }
    `,
    providers: [ModalSizing],
  })
  class Host {
    readonly shown = signal(true);
    readonly weight = signal(2);
    readonly tabs = signal(false);
  }

  function render() {
    const fixture = TestBed.createComponent(Host);
    fixture.detectChanges();
    // `providers` on the component: the directive and the test read the same instance.
    const sizing = fixture.debugElement.injector.get(ModalSizing);
    return { fixture, host: fixture.componentInstance, sizing };
  }

  it('adds up to what is on the page: a bare attribute and an unreadable value count 1, a number counts as written', () => {
    const { sizing } = render();

    expect(sizing.weight()).toBe(1 + 2 + 1);
  });

  it('follows a changed weight', () => {
    const { fixture, host, sizing } = render();

    host.weight.set(7);
    fixture.detectChanges();

    expect(sizing.weight()).toBe(1 + 7 + 1);
  });

  it('takes its weight away when it leaves the page', () => {
    const { fixture, host, sizing } = render();

    host.shown.set(false);
    fixture.detectChanges();

    expect(sizing.weight()).toBe(0);
  });

  it('makes the modal at least the size it names, and stops when it leaves', () => {
    const { fixture, host, sizing } = render();
    expect(sizing.resolved()).toBe('sm');

    host.tabs.set(true);
    fixture.detectChanges();
    expect(sizing.resolved()).toBe('xl');

    host.tabs.set(false);
    fixture.detectChanges();
    expect(sizing.resolved()).toBe('sm');
  });

  it('does nothing, and does not fail, outside a modal', () => {
    @Component({ imports: [ModalWeight, ModalMinSize], template: '<div erpModalWeight="3"></div><div erpModalMinSize="lg"></div>' })
    class Outside {}

    const fixture = TestBed.createComponent(Outside);

    expect(() => fixture.detectChanges()).not.toThrow();
  });
});

describe('finding what to focus', () => {
  const html = (markup: string) => {
    const root = document.createElement('div');
    root.innerHTML = markup;
    return root;
  };

  it('finds the first form field in document order, skipping what cannot take focus', () => {
    const root = html(`
      <button>Close</button>
      <input type="hidden" id="hidden">
      <input id="disabled" disabled>
      <div hidden><input id="in-hidden"></div>
      <div inert><input id="in-inert"></div>
      <div aria-hidden="true"><input id="in-aria-hidden"></div>
      <select id="wanted"></select>
      <input id="later">`);

    expect(firstField(root)?.id).toBe('wanted');
  });

  it('counts editable regions and custom text boxes as fields', () => {
    expect(firstField(html('<span role="textbox" id="a"></span>'))?.id).toBe('a');
    expect(firstField(html('<div contenteditable="true" id="b"></div>'))?.id).toBe('b');
    expect(firstField(html('<div contenteditable="false" id="c"></div>'))).toBeNull();
  });

  it('finds the first focusable thing, which can be a button or a link', () => {
    expect(firstFocusable(html('<p>text</p><a href="#x" id="link">x</a><button id="button">y</button>'))?.id).toBe('link');
    expect(firstFocusable(html('<button disabled>no</button><div tabindex="-1">no</div>'))).toBeNull();
    expect(firstFocusable(html('<div tabindex="0" id="t"></div>'))?.id).toBe('t');
  });

  it('returns nothing when there is nothing', () => {
    expect(firstField(html('<p>just text</p>'))).toBeNull();
    expect(firstFocusable(html('<p>just text</p>'))).toBeNull();
  });

  it('takes the element itself if it can take focus, else the first thing inside it', () => {
    const root = html('<button id="direct">a</button><span id="wrapper"><button id="inside">b</button></span>');

    expect(focusTargetWithin(root.querySelector('#direct') as HTMLElement)?.id).toBe('direct');
    expect(focusTargetWithin(root.querySelector('#wrapper') as HTMLElement)?.id).toBe('inside');
    expect(focusTargetWithin(html('<span id="empty"></span>').firstElementChild as HTMLElement)).toBeNull();
  });
});
