import { Component, signal } from '@angular/core';
import { Alert, Button, DataCell, DataColumn, DataTable, Icon, IconButton, StatusBadge, TextInput, type BadgeTone } from '@erp/ui';

interface Line {
  readonly id: number;
  readonly item: string;
  readonly quantity: number;
  readonly total: string;
}

const LINES: readonly Line[] = [
  { id: 1, item: 'Office chair', quantity: 4, total: '1,240.00' },
  { id: 2, item: 'Standing desk', quantity: 2, total: '1,980.00' },
  { id: 3, item: 'Monitor arm', quantity: 6, total: '510.00' },
  { id: 4, item: 'Desk lamp', quantity: 8, total: '344.00' },
];

const TONES: readonly { readonly tone: BadgeTone; readonly label: string }[] = [
  { tone: 'success', label: 'Active' },
  { tone: 'warning', label: 'Pending' },
  { tone: 'danger', label: 'Rejected' },
  { tone: 'info', label: 'Draft' },
  { tone: 'neutral', label: 'Inactive' },
  { tone: 'secondary', label: 'Secondary' },
  { tone: 'accent', label: 'Accent' },
];

/**
 * What the choices of the Settings screens look like in place: the things a screen is made of, drawn with the real components, so that every choice
 * (the colours, the corners, the depth, the buttons, the fields, the table, the icons) is seen on what it changes. It holds nothing and says nothing
 * that matters: it is a sample.
 */
@Component({
  selector: 'erp-appearance-sample',
  imports: [Alert, Button, DataCell, DataColumn, DataTable, Icon, IconButton, StatusBadge, TextInput],
  templateUrl: './appearance-sample.html',
  styleUrl: './appearance-sample.scss',
})
export class AppearanceSample {
  protected readonly lines = LINES;
  protected readonly tones = TONES;
  protected readonly supplier = signal<string | null>('Northwind Traders');
  protected readonly byId = (line: Line) => line.id;
}
