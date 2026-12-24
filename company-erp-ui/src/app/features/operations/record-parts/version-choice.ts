import { Component, computed, effect, input, output } from '@angular/core';
import { takeUntilDestroyed } from '@angular/core/rxjs-interop';
import { FormControl, ReactiveFormsModule } from '@angular/forms';
import { Select, type SelectOption } from '@erp/ui';
import { moment, versionName } from '../supplier-quotations/quotation-models';

/** A version of a record that can be looked at: 0 is the original. */
export interface VersionToLookAt {
  readonly number: number;
  /** What it is told by, besides its number: where it stands, or when it was settled. */
  readonly description?: string;
}

/** A version of a price comparison or a cost sheet, as the server lists them: when it was completed or approved, and by whom, or nothing while it has not been. */
export interface RecordVersion {
  readonly number: number;
  readonly settledAt: string | null;
  readonly settledByName: string | null;
}

/** The versions of such a record to choose from; `settled` is the word for what settles one ("Approved"). */
export const versionsToLookAt = (versions: readonly RecordVersion[] | undefined, settled: string): readonly VersionToLookAt[] =>
  (versions ?? []).map(({ number, settledAt }) => ({ number, description: settledAt === null ? `Not ${settled.toLowerCase()} yet` : `${settled} on ${moment(settledAt)}` }));

/**
 * Which version of a record is looked at: the original, or one of the revisions. There is nothing to choose, and nothing to see, while a record has only one.
 *
 * It asks, and the window decides: what a person typed may not be lost, and another version has to be read first. So the version that is shown stays the one that is named here until the window shows
 * another.
 */
@Component({
  selector: 'erp-version-choice',
  host: { '[style.display]': "options().length < 2 ? 'none' : null" },
  imports: [ReactiveFormsModule, Select],
  template: `
    @if (options().length > 1) {
      <erp-select variant="chip" size="md" icon="layers" ariaLabel="Version" [options]="options()" [formControl]="choice" />
    }
  `,
  styles: `
    :host {
      display: block;
    }
  `,
})
export class VersionChoice {
  /** The latest first. */
  readonly versions = input.required<readonly VersionToLookAt[] | null | undefined>();
  /** The number of the version the window shows. */
  readonly shown = input.required<number>();
  /** Something is being done: another one cannot be asked for. */
  readonly busy = input(false);

  /** The person wants to look at another one. */
  readonly chosen = output<number>();

  protected readonly choice = new FormControl(0, { nonNullable: true });
  protected readonly options = computed<readonly SelectOption<number>[]>(() =>
    (this.versions() ?? []).map(({ number, description }) => ({ value: number, label: versionName(number), description })),
  );

  constructor() {
    effect(() => this.choice.setValue(this.shown(), { emitEvent: false }));
    effect(() => (this.busy() ? this.choice.disable({ emitEvent: false }) : this.choice.enable({ emitEvent: false })));
    this.choice.valueChanges.pipe(takeUntilDestroyed()).subscribe((number) => {
      const shown = this.shown();
      if (number !== shown) {
        this.choice.setValue(shown, { emitEvent: false });
        this.chosen.emit(number);
      }
    });
  }
}
