import { Component } from '@angular/core';
import { BarList, Card, DonutChart, Meter, StatTile, TrendChart, type BarListItem, type DonutSegment, type StatusTone, type TrendSeries } from '@erp/ui';

/**
 * The UI kit's "figures" cards: the stat tile, the bar list, the meter, the donut chart and the trend chart, in every variant and state. Owned by that
 * group; the page (ui-kit.html) only places it. The figures are made up.
 */
@Component({
  selector: 'erp-kit-figures',
  imports: [BarList, Card, DonutChart, Meter, StatTile, TrendChart],
  templateUrl: './figures-section.html',
  styleUrl: './figures-section.scss',
})
export class KitFiguresSection {
  protected readonly stages: readonly { readonly label: string; readonly tone: StatusTone; readonly value: number }[] = [
    { label: 'Draft', tone: 'neutral', value: 3 },
    { label: 'Waiting for approval', tone: 'info', value: 2 },
    { label: 'Returned', tone: 'warning', value: 0 },
    { label: 'Approved', tone: 'success', value: 1 },
    { label: 'Overdue', tone: 'danger', value: 4 },
  ];

  protected readonly groups: readonly BarListItem[] = [
    { label: 'Mechanical', detail: '14', value: 372, description: '28% of the items', route: '/dev/ui-kit', queryParams: { group: 14 } },
    { label: 'Electrical', detail: '32', value: 136, description: '10% of the items', route: '/dev/ui-kit', queryParams: { group: 32 } },
    { label: 'General equipment and materials, with a name long enough to be cut where the room runs out', detail: '84', value: 113, description: '8% of the items', route: '/dev/ui-kit', queryParams: { group: 84 } },
    { label: 'Instruments', detail: '34', value: 93, description: '7% of the items', route: '/dev/ui-kit', queryParams: { group: 34 } },
    { label: 'Lab requisites', detail: '54', value: 1, description: 'under 1% of the items', route: '/dev/ui-kit', queryParams: { group: 54 } },
  ];

  protected readonly categories: readonly DonutSegment[] = [
    { label: 'Manufacturer', value: 5681, tone: 'primary', description: '70% of the suppliers', route: '/dev/ui-kit', queryParams: { category: 1 } },
    { label: 'Stockist', value: 1200, tone: 'accent', description: '15% of the suppliers', route: '/dev/ui-kit', queryParams: { category: 2 } },
    { label: 'Distributer', value: 600, tone: 'secondary', description: '7% of the suppliers' },
    { label: 'Other categories', value: 182, tone: 'neutral' },
    { label: 'No category', value: 400, tone: 'muted' },
  ];

  /** The tones of a status, for a ring of the stages of a document. */
  protected readonly stagesRing: readonly DonutSegment[] = [
    { label: 'Draft', value: 3, tone: 'neutral' },
    { label: 'Approved', value: 5, tone: 'success' },
    { label: 'Overdue', value: 1, tone: 'danger' },
  ];

  protected readonly days = ['11 Dec', '12 Dec', '13 Dec', '14 Dec', '15 Dec', '16 Dec', '17 Dec'];
  protected readonly lists: readonly TrendSeries[] = [
    { label: 'Suppliers', tone: 'primary', values: [920, 920, 922, 922, 8063, 8063, 8063] },
    { label: 'Items', tone: 'accent', values: [0, 0, 9, 1301, 1310, 1331, 1331] },
    { label: 'Customers', tone: 'secondary', values: [84, 84, 84, 84, 84, 84, 84] },
  ];
  protected readonly visits: readonly TrendSeries[] = [{ label: 'Sign-ins', tone: 'primary', values: [4, 9, 2, 14, 21, 12, 17] }];

  protected readonly countries: readonly BarListItem[] = [
    { label: 'China', value: 897 },
    { label: 'India', value: 726 },
    { label: 'United States', value: 587 },
    { label: 'Nowhere yet', value: 0 },
  ];
}
