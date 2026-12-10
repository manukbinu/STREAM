import { Component } from '@angular/core';
import { EmptyState, Page, PageHeader } from '@erp/ui';

/** The page after signing in. The dashboard is not built yet, so it says so, and nothing more. */
@Component({
  selector: 'erp-dashboard-page',
  imports: [EmptyState, Page, PageHeader],
  template: `
    <erp-page>
      <erp-page-header heading="Dashboard" />
      <erp-empty-state icon="construction" size="lg" heading="Coming soon" description="The dashboard is not ready yet." />
    </erp-page>
  `,
})
export class DashboardPage {}
