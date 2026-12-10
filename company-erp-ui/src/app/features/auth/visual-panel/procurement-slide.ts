import { Component } from '@angular/core';
import { Icon } from '@erp/ui';
import { PRODUCT_COPY } from '../sign-in-copy';

/** The procurement slide: one purchase request on its way from being asked for to being ordered. */
@Component({
  selector: 'erp-procurement-slide',
  imports: [Icon],
  template: `
    <h3 class="title">{{ copy.title }}</h3>
    <div class="preview">
      <p class="strong">{{ copy.request }}</p>
      <ol class="steps">
        @for (step of copy.steps; track step) {
          <li class="step">
            <span class="check" aria-hidden="true"><erp-icon name="check" size="sm" /></span>
            <span class="quiet">{{ step }}</span>
          </li>
        }
      </ol>
    </div>
  `,
  styleUrls: ['./slides.scss', './procurement-slide.scss'],
})
export class ProcurementSlide {
  protected readonly copy = PRODUCT_COPY.procurement;
}
