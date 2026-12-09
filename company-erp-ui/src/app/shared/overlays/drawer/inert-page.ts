/** What is not part of the page: it has nothing to read or press. */
const NOT_PAGE: ReadonlySet<string> = new Set(['script', 'style', 'link', 'template', 'noscript']);

/**
 * Makes the page behind a layer inert: nobody can reach it with the keyboard, the pointer or a screen reader until the layer is gone. It
 * puts `inert` on every child of `<body>` except `keep` (the CDK's overlay container, where the layer is), what is not content, and what
 * has to stay alive: the live regions the toasts are announced in (`aria-live`) and anything that is a popover. Returns the function that
 * gives the page back, which also leaves alone anything that was already inert and is still.
 */
export function makePageInert(document: Document, keep: Element | null): () => void {
  const changed = new Map<Element, string | null>();

  for (const child of Array.from(document.body.children)) {
    if (child === keep || NOT_PAGE.has(child.localName) || child.hasAttribute('aria-live') || child.hasAttribute('popover')) {
      continue;
    }

    changed.set(child, child.getAttribute('inert'));
    child.setAttribute('inert', '');
  }

  return () => {
    for (const [element, before] of changed) {
      if (before === null) {
        element.removeAttribute('inert');
      } else {
        element.setAttribute('inert', before);
      }
    }
    changed.clear();
  };
}
