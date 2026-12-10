import { Component } from '@angular/core';
import { Avatar, StatusBadge } from '@erp/ui';
import { PRODUCT_COPY } from '../sign-in-copy';

/** The HR slide: a few people, and where each one stands. */
@Component({
  selector: 'erp-hr-slide',
  imports: [Avatar, StatusBadge],
  template: `
    <h3 class="title">{{ copy.title }}</h3>
    <ul class="preview">
      @for (person of copy.people; track person.name) {
        <li class="person">
          <erp-avatar size="sm" [name]="person.name" />
          <span class="who">
            <span class="strong">{{ person.name }}</span>
            <span class="quiet">{{ person.role }}</span>
          </span>
          <erp-status-badge [tone]="person.tone" [label]="person.status" />
        </li>
      }
    </ul>
  `,
  styleUrls: ['./slides.scss', './hr-slide.scss'],
})
export class HrSlide {
  protected readonly copy = PRODUCT_COPY.hr;
}
