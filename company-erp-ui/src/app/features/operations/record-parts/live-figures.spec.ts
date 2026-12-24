import { EnvironmentInjector, createEnvironmentInjector, runInInjectionContext } from '@angular/core';
import { TestBed } from '@angular/core/testing';
import { ApiError } from '@erp/core';
import { Subject, throwError } from 'rxjs';
import { afterEach, beforeEach, vi } from 'vitest';
import { SUPPLIES, comparisonDetail, comparisonFigures, gasket, valve } from '../../../../testing/comparison';
import { ComparisonDecisions } from '../price-comparisons/comparison-decisions';
import type { ComparisonDetail, ComparisonFigures, ComparisonInput } from '../price-comparisons/comparison-models';
import { LiveFigures } from './live-figures';

// A price comparison is the record it is tried with: whatever is decided in it changes its figures.
describe('LiveFigures', () => {
  let asked: { readonly input: ComparisonInput; readonly answer: Subject<ComparisonFigures> }[];
  let decisions: ComparisonDecisions;
  let workings: LiveFigures<ComparisonFigures, ComparisonInput, Pick<ComparisonDetail, 'figures' | 'remarks'>>;
  let scope: EnvironmentInjector;
  const workOut = vi.fn((input: ComparisonInput) => {
    const answer = new Subject<ComparisonFigures>();
    asked.push({ input, answer });
    return answer.asObservable();
  });

  beforeEach(() => {
    vi.useFakeTimers();
    asked = [];
    workOut.mockClear();
    scope = createEnvironmentInjector([], TestBed.inject(EnvironmentInjector));
    runInInjectionContext(scope, () => {
      decisions = new ComparisonDecisions();
      workings = new LiveFigures(decisions, workOut);
    });
    workings.start(comparisonDetail());
  });

  afterEach(() => {
    vi.useRealTimers();
  });

  /** The server answers the question it was asked last. */
  const answerWith = (figures: ComparisonFigures, which = asked.length - 1) => {
    asked[which].answer.next(figures);
    asked[which].answer.complete();
  };
  const fail = (failure: ApiError, which = asked.length - 1) => asked[which].answer.error(failure);

  it('starts with the figures of what is saved, and asks for none', () => {
    vi.advanceTimersByTime(5000);

    expect(workings.figures().stamp).toBe('stamp-1');
    expect(workings.current()).toBe(true);
    expect(workOut).not.toHaveBeenCalled();
  });

  it('has what is decided worked out a moment after the last decision, and shows the figures before until the answer is there', () => {
    decisions.choose(gasket(), SUPPLIES);
    vi.advanceTimersByTime(200);
    decisions.choose(valve(), 'left_out');
    vi.advanceTimersByTime(200);
    expect(workOut).not.toHaveBeenCalled();

    vi.advanceTimersByTime(100);
    expect(asked).toHaveLength(1);
    expect(asked[0].input.lines.map((line) => line.key)).toEqual(['rfq-101', 'rfq-102']);
    expect(workings.current()).toBe(false);
    expect(workings.figures().stamp).toBe('stamp-1');

    answerWith(comparisonFigures({ stamp: 'stamp-2', selectedTotal: 2442 }));
    expect(workings.figures().selectedTotal).toBe(2442);
    expect(workings.current()).toBe(true);
  });

  it('drops the answer to what is no longer decided', () => {
    decisions.choose(gasket(), SUPPLIES);
    vi.advanceTimersByTime(300);
    decisions.choose(gasket(), 'left_out');
    vi.advanceTimersByTime(300);
    expect(asked).toHaveLength(2);

    answerWith(comparisonFigures({ stamp: 'old' }), 0);
    expect(workings.figures().stamp).toBe('stamp-1');
    answerWith(comparisonFigures({ stamp: 'new' }), 1);
    expect(workings.figures().stamp).toBe('new');
  });

  it('asks for nothing when a decision is taken back before it was worked out', () => {
    decisions.form.controls.currency.setValue('EUR');
    vi.advanceTimersByTime(100);
    decisions.form.controls.currency.setValue('USD');
    vi.advanceTimersByTime(5000);

    expect(workOut).not.toHaveBeenCalled();
    expect(workings.current()).toBe(true);
  });

  it('asks for nothing while the currency cannot be read, and never sends the remarks', () => {
    decisions.form.controls.currency.setValue('US');
    vi.advanceTimersByTime(5000);
    expect(workOut).not.toHaveBeenCalled();

    decisions.form.controls.remarks.setValue('For the shutdown');
    decisions.form.controls.currency.setValue('AED');
    vi.advanceTimersByTime(300);
    expect(asked[0].input).toMatchObject({ currency: 'AED', remarks: null });
  });

  it('says that the server takes its time only when it does', () => {
    decisions.choose(gasket(), SUPPLIES);
    vi.advanceTimersByTime(250 + 600);
    expect(workings.late()).toBe(false);

    vi.advanceTimersByTime(200);
    expect(workings.late()).toBe(true);

    answerWith(comparisonFigures());
    expect(workings.late()).toBe(false);
  });

  it('says why nothing could be worked out, keeps the figures before it, and tries again when it is told to', async () => {
    decisions.choose(gasket(), SUPPLIES);
    vi.advanceTimersByTime(300);
    fail(new ApiError(503, 'service.unavailable', 'The service is not available.'));

    expect(workings.failure()?.code).toBe('service.unavailable');
    expect(workings.refused()?.sent.lines.map((line) => line.key)).toEqual(['rfq-101']);
    expect(workings.figures().stamp).toBe('stamp-1');
    expect(workings.current()).toBe(false);

    const again = workings.settle();
    await vi.advanceTimersByTimeAsync(1);
    answerWith(comparisonFigures({ stamp: 'stamp-2' }));
    expect(await again).toBe(true);
    expect(workings.failure()).toBeNull();
  });

  it('waits for the figures of what is on screen without waiting for the pause', async () => {
    expect(await workings.settle()).toBe(true);
    expect(workOut).not.toHaveBeenCalled();

    decisions.choose(gasket(), SUPPLIES);
    const settled = workings.settle();
    await vi.advanceTimersByTimeAsync(1);
    expect(asked).toHaveLength(1);
    // The person goes on while it is being worked out: that is waited for instead, after the pause there always is.
    decisions.choose(valve(), 'left_out');
    answerWith(comparisonFigures({ stamp: 'half' }));
    await vi.advanceTimersByTimeAsync(250);
    expect(asked).toHaveLength(2);
    expect(workings.figures().stamp).toBe('stamp-1');
    answerWith(comparisonFigures({ stamp: 'whole' }));

    expect(await settled).toBe(true);
    expect(workings.figures().stamp).toBe('whole');
  });

  it('does not wait for what cannot be worked out', async () => {
    decisions.form.controls.currency.setValue('US');
    expect(await workings.settle()).toBe(false);

    decisions.form.controls.currency.setValue('AED');
    workOut.mockImplementationOnce(() => throwError(() => new ApiError(400, 'validation_failed', 'There is no currency AED.')));
    const refused = workings.settle();
    await vi.advanceTimersByTimeAsync(1);
    expect(await refused).toBe(false);
    expect(workings.failure()?.code).toBe('validation_failed');
  });

  it('has everything worked out again although nothing was decided: a price may be another by now', async () => {
    const refreshed = workings.refresh();
    await vi.advanceTimersByTimeAsync(1);
    expect(asked[0].input).toEqual({ currency: 'USD', rates: [], remarks: null, lines: [] });
    answerWith(comparisonFigures({ stamp: 'stamp-9' }));

    expect(await refreshed).toBe(true);
    expect(workings.figures().stamp).toBe('stamp-9');
  });

  it('ends with the window', () => {
    decisions.choose(gasket(), SUPPLIES);
    scope.destroy();
    vi.advanceTimersByTime(5000);

    expect(workOut).not.toHaveBeenCalled();
  });
});
