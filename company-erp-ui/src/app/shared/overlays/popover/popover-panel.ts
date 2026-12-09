import { NgTemplateOutlet } from '@angular/common';
import { Component, TemplateRef, input } from '@angular/core';

/** The role of the element that holds a panel's content. Without one, the content brings its own (a select's list sits under its search box). */
export type PanelRole = 'dialog' | 'listbox' | 'menu';

/**
 * The glass panel every anchored overlay draws (docs/adr/0014): a popover, a menu, the list of a select. The CDK puts it in the overlay
 * container; `PopoverController` creates it and sets these inputs. It is internal: a feature asks for a popover, a menu or a select.
 *
 * The glass is the panel's background only. What scrolls is the element inside it, so nothing that scrolls is blurred.
 */
@Component({
  selector: 'erp-popover-panel',
  imports: [NgTemplateOutlet],
  templateUrl: './popover-panel.html',
  styleUrl: './popover-panel.scss',
  host: { '[style.--_min-width]': 'minWidth()' },
})
export class PopoverPanel {
  readonly template = input.required<TemplateRef<unknown>>();
  readonly role = input<PanelRole | null>(null);
  /** The accessible name of the element that has the role. */
  readonly label = input<string | undefined>(undefined);
  readonly panelId = input.required<string>();
  /** A CSS length: the panel is at least this wide (it matches the width of its trigger). */
  readonly minWidth = input<string | null>(null);
  /** Whether the panel itself scrolls when it is taller than the window allows. A select's list scrolls on its own, below its search box. */
  readonly scrolls = input(true);
}
