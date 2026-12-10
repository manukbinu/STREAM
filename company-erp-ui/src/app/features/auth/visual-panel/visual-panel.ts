import { NgOptimizedImage } from '@angular/common';
import { Component, booleanAttribute, input } from '@angular/core';
import { SIGN_IN_BRAND } from '@erp/theme';
import { Carousel, CarouselSlide } from '@erp/ui';
import { PRODUCT_COPY } from '../sign-in-copy';
import { FinanceSlide } from './finance-slide';
import { HrSlide } from './hr-slide';
import { ProcurementSlide } from './procurement-slide';

/**
 * The product's side of the sign-in page: the photograph (or the navy gradient) under an overlay, the logo and the company behind the product, what it
 * does, a slide for each of its three parts, and the countries it is made for. It is fixed: nothing an organization chooses in Settings changes it.
 *
 * How much of it there is depends on the room: all of it on a desktop, the logo and the headline on a tablet, a band with the logo on a phone.
 */
@Component({
  selector: 'erp-visual-panel',
  imports: [NgOptimizedImage, Carousel, CarouselSlide, FinanceSlide, HrSlide, ProcurementSlide],
  templateUrl: './visual-panel.html',
  styleUrl: './visual-panel.scss',
})
export class VisualPanel {
  /** Whether there is room for the photograph. A phone neither shows it nor fetches it. */
  readonly photograph = input(true, { transform: booleanAttribute });

  protected readonly brand = SIGN_IN_BRAND;
  protected readonly copy = PRODUCT_COPY;
}
