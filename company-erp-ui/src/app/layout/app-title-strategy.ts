import { Title } from '@angular/platform-browser';
import { RouterStateSnapshot, TitleStrategy } from '@angular/router';
import { Service, inject } from '@angular/core';
import { BrandingService } from '@erp/core';
import { SIGN_IN_BRAND } from '@erp/theme';

/**
 * The browser tab says where you are and in what: "Companies · Northwind Traders", or just the name on a page without a title. The sign-in pages (route data
 * `productTitle`) name the product instead, as the page itself does: there may be more than one company.
 */
@Service()
export class AppTitleStrategy extends TitleStrategy {
  private readonly title = inject(Title);
  private readonly branding = inject(BrandingService);

  override updateTitle(snapshot: RouterStateSnapshot): void {
    const page = this.buildTitle(snapshot);
    const name = snapshot.root.firstChild?.data['productTitle'] ? SIGN_IN_BRAND.productName : this.branding.displayName();
    this.title.setTitle(page ? `${page} · ${name}` : name);
  }
}
