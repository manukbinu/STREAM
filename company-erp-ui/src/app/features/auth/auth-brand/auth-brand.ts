import { NgOptimizedImage } from '@angular/common';
import { Component, input } from '@angular/core';
import { SIGN_IN_BRAND } from '@erp/theme';

/**
 * Whose page this is, at the top of the sign-in panel. With a logo of its own (Settings, Login page) the organization's logo has a row to itself, as wide
 * as the form, shown whole whatever its shape; without one, it is the product's mark and name. No company is named: there may be more than one.
 */
@Component({
  selector: 'erp-auth-brand',
  imports: [NgOptimizedImage],
  template: `
    <header class="brand">
      @if (logoUrl(); as logo) {
        <span class="logo"><img alt="" fill priority sizes="25rem" [ngSrc]="logo" /></span>
      } @else {
        <img class="mark" alt="" width="48" height="48" priority [ngSrc]="brand.logo" />
        <p class="product">{{ brand.productName }}</p>
      }
    </header>
  `,
  styleUrl: './auth-brand.scss',
})
export class AuthBrand {
  /** The organization's own logo, or null for the product's mark. */
  readonly logoUrl = input<string | null>(null);

  protected readonly brand = SIGN_IN_BRAND;
}
