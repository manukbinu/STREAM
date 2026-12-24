import { Component, computed, input, output } from '@angular/core';
import { ReactiveFormsModule } from '@angular/forms';
import { Button, FormGrid, TextInput } from '@erp/ui';
import { rateDay, rateText, type ExchangeRate, type RateFields, type RateSource } from './exchange-rates';

/**
 * What every foreign currency of a record is worth in the record's own, as fields. A rate is the day's until somebody types another, which is then said beside it; an empty field takes the day's
 * again. Fields that belong with them (the currency itself, the profit) are written inside it and stand before them.
 */
@Component({
  selector: 'erp-exchange-rates',
  imports: [ReactiveFormsModule, Button, FormGrid, TextInput],
  template: `
    <erp-form-grid>
      <ng-content />
      @for (row of rows(); track row.currency) {
        <erp-text-input [label]="row.label" [formControl]="row.control" inputmode="decimal" autocomplete="off" [placeholder]="row.placeholder" [hint]="row.hint" />
      }
    </erp-form-grid>
    @if (rows().length > 0) {
      <p class="source">
        <erp-button size="sm" icon="refresh-cw" [loading]="renewing()" [disabled]="busy()" (action)="renew.emit()">Use today's rates</erp-button>
        <span>Rates by open.er-api.com.</span>
      </p>
    }
  `,
  styles: `
    .source {
      display: flex;
      flex-wrap: wrap;
      align-items: center;
      gap: var(--erp-space-2) var(--erp-space-3);
      margin: var(--erp-space-3) 0 0;
      color: var(--erp-color-text-muted);
      font-size: var(--erp-font-size-sm);
    }
  `,
})
export class ExchangeRates {
  /** The currency of the record. Until it is chosen there is nothing a rate could be into. */
  readonly into = input.required<string | null>();
  /** The rates as they were last worked with. */
  readonly rates = input.required<readonly ExchangeRate[]>();
  readonly fields = input.required<RateFields>();
  /** Where the rate of each currency is from, as the person has decided it. */
  readonly sources = input.required<Readonly<Record<string, RateSource>>>();
  /** Something else is being done. */
  readonly busy = input(false);
  /** The day's rates are being asked for. */
  readonly renewing = input(false);

  /** The person wants the day's rate for every currency. */
  readonly renew = output<void>();

  protected readonly rows = computed(() => {
    const into = this.into();
    const sources = this.sources();
    const { controls } = this.fields().record;
    return into === null
      ? []
      : this.rates()
          .filter((rate) => rate.currency in controls)
          .map((rate) => {
            const typed = sources[rate.currency] === 'typed' || (sources[rate.currency] === 'kept' && rate.byHand);
            const todays = rate.todays === null ? null : rateText(rate.todays);
            return {
              currency: rate.currency,
              label: `1 ${rate.currency} in ${into}`,
              control: controls[rate.currency].controls.text,
              placeholder: todays ?? undefined,
              hint: typed
                ? `Typed.${todays === null ? '' : ` Today's rate is ${todays}.`}`
                : rate.rate === null
                  ? `No rate is known for ${rate.currency}. Type one.`
                  : sources[rate.currency] === 'today' || rate.asOf === null
                    ? "Today's rate"
                    : `Rate of ${rateDay(rate.asOf)}`,
            };
          });
  });
}
