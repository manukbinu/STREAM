import { Component } from '@angular/core';
import { PRODUCT_COPY } from '../sign-in-copy';

/** The finance slide: this month's invoices as a small trend, and what has to be paid this week, in dirhams and in rupees. */
@Component({
  selector: 'erp-finance-slide',
  template: `
    <h3 class="title">{{ copy.title }}</h3>
    <div class="figures">
      <div class="preview">
        <p class="quiet">{{ copy.invoices }}</p>
        <p class="amount">{{ copy.invoiceCount }}</p>
        <div class="trend" role="img" [attr.aria-label]="copy.trendLabel">
          @for (height of copy.trend; track $index) {
            <span class="bar" [style.height.%]="height"></span>
          }
        </div>
      </div>
      <div class="preview">
        <p class="quiet">{{ copy.payables }}</p>
        @for (amount of copy.amounts; track amount) {
          <p class="amount">{{ amount }}</p>
        }
      </div>
    </div>
  `,
  styleUrls: ['./slides.scss', './finance-slide.scss'],
})
export class FinanceSlide {
  protected readonly copy = PRODUCT_COPY.finance;
}
