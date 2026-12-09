/** The longest a panel waits for its exit animation. Whatever happens to the animation, a panel that was told to go does. */
export const MAX_LEAVE_MS = 400;

/**
 * Starts a panel's exit animation (the stylesheet plays it for `[data-closing]`) and resolves when it is over. Asking the browser what
 * is running, instead of guessing a duration, means a person who asked for reduced motion (whose animations last no time) is not kept
 * waiting. Where there is no animation support (the unit tests) it resolves at once.
 */
export async function playLeave(element: HTMLElement, maxWait = MAX_LEAVE_MS): Promise<void> {
  element.setAttribute('data-closing', '');
  if (typeof element.getAnimations !== 'function') {
    return;
  }

  element.getBoundingClientRect(); // makes the browser compute the style the exit animation starts from
  const exits = element.getAnimations().filter((animation) => animation.effect?.getComputedTiming().iterations !== Infinity);
  if (exits.length === 0) {
    return;
  }

  let timer: ReturnType<typeof setTimeout> | undefined;
  await Promise.race([
    Promise.allSettled(exits.map((animation) => animation.finished)),
    new Promise((resolve) => (timer = setTimeout(resolve, maxWait))),
  ]);
  clearTimeout(timer);
}
