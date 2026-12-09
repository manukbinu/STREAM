import { Component, inject } from '@angular/core';
import { Router } from '@angular/router';
import { Button, ErrorPage } from '@erp/ui';

/** Where a person lands who opened a page they have no permission for. (The API refuses it too; this only spares them a page that cannot work.) */
@Component({
  selector: 'erp-forbidden-page',
  imports: [Button, ErrorPage],
  template: `
    <erp-error-page kind="forbidden">
      <erp-button erpErrorPageActions variant="primary" icon="house" (action)="goHome()">Go to the home page</erp-button>
    </erp-error-page>
  `,
})
export class ForbiddenPage {
  private readonly router = inject(Router);

  protected goHome(): void {
    void this.router.navigateByUrl('/');
  }
}
