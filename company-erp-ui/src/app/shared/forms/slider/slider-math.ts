// What a slider does with numbers: keeping a value on its steps, within its ends, and what the keys do. Pure, so that it is tested without a browser.

/** How many places a step has after the point: `0.25` has two. Sums of steps are written back to this many, so that 0.1 + 0.2 is 0.3. */
export function placesOf(step: number): number {
  const text = String(step);
  const exponent = /e-(\d+)$/i.exec(text);
  if (exponent !== null) {
    return Number(exponent[1]);
  }
  return text.includes('.') ? text.length - text.indexOf('.') - 1 : 0;
}

export interface Scale {
  readonly min: number;
  readonly max: number;
  readonly step: number;
}

/** A scale that makes sense whatever it was given: the ends the right way round, a step that is a positive number. */
export function scaleOf(min: number, max: number, step: number): Scale {
  const low = Number.isFinite(min) ? min : 0;
  const high = Number.isFinite(max) ? Math.max(max, low) : low + 100;
  return { min: low, max: high, step: Number.isFinite(step) && step > 0 ? step : 1 };
}

/** The step a value is nearest to, kept within the ends. As the browser's own field does, a scale whose end is not on a step stops at the last step before it (0 to 10 by 3 ends at 9). */
export function snap(value: number, scale: Scale): number {
  const places = Math.max(placesOf(scale.step), placesOf(scale.min));
  const last = Math.floor((scale.max - scale.min) / scale.step + 1e-9);
  const steps = Math.min(last, Math.max(0, Math.round((value - scale.min) / scale.step)));
  return Number((scale.min + steps * scale.step).toFixed(places));
}

/** How many positions a scale has. */
export function positions(scale: Scale): number {
  return Math.floor((scale.max - scale.min) / scale.step + 1e-9) + 1;
}

/** Where a value is along the scale, 0 to 1. */
export function ratio(value: number, scale: Scale): number {
  return scale.max === scale.min ? 0 : Math.min(1, Math.max(0, (value - scale.min) / (scale.max - scale.min)));
}

/** A page of steps: a tenth of the way along, and never less than a step. */
export function pageOf(scale: Scale): number {
  return Math.max(scale.step, Math.round((scale.max - scale.min) / 10 / scale.step) * scale.step);
}

/** What a key does to a value, or `null` when it does nothing. `direction` is 1 in a language read from left to right and -1 in one read from right to left. */
export function afterKey(key: string, value: number, scale: Scale, direction: 1 | -1): number | null {
  switch (key) {
    case 'ArrowRight':
      return snap(value + direction * scale.step, scale);
    case 'ArrowLeft':
      return snap(value - direction * scale.step, scale);
    case 'ArrowUp':
      return snap(value + scale.step, scale);
    case 'ArrowDown':
      return snap(value - scale.step, scale);
    case 'PageUp':
      return snap(value + pageOf(scale), scale);
    case 'PageDown':
      return snap(value - pageOf(scale), scale);
    case 'Home':
      return scale.min;
    case 'End':
      return snap(scale.max, scale);
    default:
      return null;
  }
}
