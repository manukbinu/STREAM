import { computed, signal, type Signal } from '@angular/core';
import { takeUntilDestroyed } from '@angular/core/rxjs-interop';
import type { AbstractControl } from '@angular/forms';
import { ApiError } from '@erp/core';
import { EMPTY, Subject, catchError, defer, distinctUntilChanged, finalize, firstValueFrom, map, of, switchMap, timer, type Observable } from 'rxjs';

/** How long a person has to stop before what they decided is worked out: an arrow key goes through the choices of a row one after another. */
const PAUSE_MS = 250;

/** An answer that takes longer than this is said to be on its way. */
const LATE_MS = 700;

/** What a person decides in the window of a record whose figures the server works out: one form, and what is sent of it. */
export interface Decisions<TFigures, TInput, TRecord> {
  readonly form: AbstractControl;
  /** The question that stands, as text: another one as soon as anything is decided that the figures depend on. Null while something in it cannot be read, because nothing can be worked out with it. */
  readonly asked: Signal<string | null>;
  /** The same as it is sent. */
  question(): TInput;
  /** Makes what is saved what the form holds. */
  fill(record: TRecord): void;
  /** Keeps the form in step with what was worked out. What the person decided stays. */
  follow(figures: TFigures): void;
}

/** What was sent, and why nothing could be worked out with it. */
export interface Refused<TInput> {
  readonly failure: ApiError;
  readonly sent: TInput;
}

interface Answer<TFigures, TInput> {
  readonly asked: string | null;
  readonly figures: TFigures | null;
  readonly refused: Refused<TInput> | null;
}

/**
 * The figures of a record as a person is deciding about it (docs/adr/0069, 0070). Whatever is decided goes to the server a moment later, which works everything out; until its answer is there, the
 * figures before it stay on screen, and an answer to something older is dropped. Nothing is saved by it.
 *
 * It is made in an injection context (a field of the window), and ends with it.
 */
export class LiveFigures<TFigures, TInput, TRecord extends { readonly figures: TFigures }> {
  private readonly run = new Subject<number | null>();
  private readonly answers = new Subject<Answer<TFigures, TInput>>();
  /** What the figures on screen were worked out for. */
  private readonly workedOutFor = signal<string | null>(null);
  private readonly held = signal<TFigures | null>(null);

  /** What the window draws. There are none before the first `start`. */
  readonly figures = computed(() => this.held() as TFigures);
  /** What was decided last could not be worked out; the figures on screen are those before it. */
  readonly refused = signal<Refused<TInput> | null>(null);
  readonly failure = computed(() => this.refused()?.failure ?? null);
  /** The server is taking its time. */
  readonly late = signal(false);
  /** The figures are those of what is on screen. */
  readonly current = computed(() => this.workedOutFor() !== null && this.workedOutFor() === this.decisions.asked());

  constructor(
    private readonly decisions: Decisions<TFigures, TInput, TRecord>,
    private readonly workOut: (input: TInput) => Observable<TFigures>,
  ) {
    this.run
      .pipe(
        switchMap((pause) => (pause === null ? EMPTY : timer(pause).pipe(switchMap(() => this.ask())))),
        takeUntilDestroyed(),
      )
      .subscribe((answer) => this.take(answer));
    decisions.form.events
      .pipe(
        map(() => decisions.asked()),
        distinctUntilChanged(),
        takeUntilDestroyed(),
      )
      .subscribe((asked) => this.run.next(asked === null || asked === this.workedOutFor() ? null : PAUSE_MS));
  }

  /** Shows a record as it is saved: the form holds what it says, and the figures are its own. */
  start(record: TRecord): void {
    this.decisions.fill(record);
    this.held.set(record.figures);
    this.workedOutFor.set(this.decisions.asked());
    this.refused.set(null);
    this.run.next(null);
  }

  /** Waits until the figures are those of what is on screen. False when they could not be worked out, which is then said (`refused`). */
  async settle(): Promise<boolean> {
    while (!this.current()) {
      if (this.decisions.asked() === null) {
        return false;
      }
      const answer = firstValueFrom(this.answers);
      this.run.next(0);
      if ((await answer).refused !== null) {
        return false;
      }
    }
    return true;
  }

  /** Has everything worked out again although nothing was decided: a price, or the day's rate, may be another by now. */
  refresh(): Promise<boolean> {
    this.workedOutFor.set(null);
    return this.settle();
  }

  private ask(): Observable<Answer<TFigures, TInput>> {
    return defer(() => {
      const asked = this.decisions.asked();
      const sent = this.decisions.question();
      const waiting = timer(LATE_MS).subscribe(() => this.late.set(true));
      return this.workOut(sent).pipe(
        map((figures): Answer<TFigures, TInput> => ({ asked, figures, refused: null })),
        catchError((error: unknown) => of<Answer<TFigures, TInput>>({ asked, figures: null, refused: { failure: ApiError.from(error), sent } })),
        finalize(() => {
          waiting.unsubscribe();
          this.late.set(false);
        }),
      );
    });
  }

  private take(answer: Answer<TFigures, TInput>): void {
    this.refused.set(answer.refused);
    if (answer.figures !== null) {
      this.held.set(answer.figures);
      this.workedOutFor.set(answer.asked);
      this.decisions.follow(answer.figures);
    }
    this.answers.next(answer);
  }
}
