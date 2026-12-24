import { Component, input, output } from '@angular/core';
import { ReactiveFormsModule } from '@angular/forms';
import { TextInput } from '@erp/ui';
import { ExchangeRates } from '../record-parts/exchange-rate-fields';
import type { ComparisonDecisions } from './comparison-decisions';
import type { ComparisonFigures } from './comparison-models';

/** What the prices are compared in, and what every other currency that is quoted in is worth in it. */
@Component({
  selector: 'erp-comparison-rates',
  imports: [ReactiveFormsModule, ExchangeRates, TextInput],
  template: `
    <erp-exchange-rates
      [into]="figures().currency"
      [rates]="figures().rates"
      [fields]="decisions().rateFields"
      [sources]="decisions().rateSources()"
      [busy]="busy()"
      [renewing]="renewing()"
      (renew)="renew.emit()"
    >
      <erp-text-input label="Compare in" [formControl]="decisions().form.controls.currency" [maxlength]="3" autocomplete="off" hint="A currency of three letters, such as USD" />
    </erp-exchange-rates>
  `,
})
export class ComparisonRates {
  readonly figures = input.required<Pick<ComparisonFigures, 'currency' | 'rates'>>();
  readonly decisions = input.required<ComparisonDecisions>();
  /** Something else is being done. */
  readonly busy = input(false);
  /** The day's rates are being asked for. */
  readonly renewing = input(false);

  /** The person wants the day's rate for every currency. */
  readonly renew = output<void>();
}
