import { Component, computed, input, output } from '@angular/core';
import { Alert, Button, Disclosure, FormSection, StatusBadge } from '@erp/ui';
import { groupRemarks, remarkText, type RfqImportDetail } from './rfq-models';

/**
 * How the customer's files were read, at the top of the RFQ that was made from them: what the person has to look at ("To check": what is missing, does not
 * agree or could not be matched, in a tone of its own, and what was taken from a guess, a file name or a machine, in another, each with its word, never colour
 * alone) and what was done for them ("Done for you", shut until it is asked for). A reading that has something to look at has a button to say it was looked
 * at: the RFQ cannot be submitted while it is open, and the window says so in what is missing before a submit.
 *
 * It only says what the reading said; whether the person may say they have looked is the screen's (`canCheck`).
 */
@Component({
  selector: 'erp-rfq-import-panel',
  imports: [Alert, Button, Disclosure, FormSection, StatusBadge],
  template: `
    <erp-form-section heading="How the files were read" columns="1">
      @if (reading().status === 'reading') {
        <erp-alert tone="info">The files are still being read. The lines appear here when that is done.</erp-alert>
      }

      @if (reading().status === 'unreadable') {
        <erp-alert tone="info">The system does not know this layout yet. The files are attached; enter the lines by hand.</erp-alert>
      }

      @if (toCheck().length > 0) {
        <erp-alert [tone]="tone()" heading="To check">
          <ul class="remarks">
            @for (remark of toCheck(); track $index) {
              <li>
                <erp-status-badge [tone]="remark.severity === 'warning' ? 'warning' : 'info'" [label]="remark.severity === 'warning' ? 'Warning' : 'Check'" />&ngsp;<span class="words">{{ text(remark) }}</span>
              </li>
            }
          </ul>
          @if (reading().needsCheck && canCheck()) {
            <erp-button class="check" size="sm" icon="check" [loading]="checking()" (action)="checked.emit()">I have checked this</erp-button>
          }
        </erp-alert>
      }

      @if (reading().isChecked) {
        <p class="checked"><erp-status-badge tone="success" icon="circle-check" label="Checked" /> What is listed above was looked at.</p>
      }

      @if (done().length > 0) {
        <erp-disclosure [label]="'Done for you (' + done().length + ')'">
          <ul class="remarks">
            @for (remark of done(); track $index) {
              <li><span class="words">{{ text(remark) }}</span></li>
            }
          </ul>
        </erp-disclosure>
      }

      @if (reading().status === 'ready' && toCheck().length === 0 && done().length === 0) {
        <p class="quiet">The files were read, and there is nothing in them to look at.</p>
      }
    </erp-form-section>
  `,
  styles: `
    :host {
      display: block;
      min-width: 0;
    }

    .remarks {
      display: grid;
      gap: var(--erp-space-2);
      margin: 0;
      padding: 0;
      list-style: none;
    }

    li {
      display: flex;
      flex-wrap: wrap;
      align-items: baseline;
      gap: var(--erp-space-2);
    }

    .words {
      min-width: 0;
      overflow-wrap: anywhere;
    }

    .check {
      display: inline-block;
      margin-block-start: var(--erp-space-3);
    }

    .checked,
    .quiet {
      margin: 0;
    }

    .quiet {
      color: var(--erp-color-text-muted);
    }
  `,
})
export class RfqImportPanel {
  /** How the files were read. */
  readonly reading = input.required<RfqImportDetail>();
  /** The person may say they have looked: they may change RFQs. */
  readonly canCheck = input(false);
  /** Saying so is on its way. */
  readonly checking = input(false);
  /** The person pressed "I have checked this". */
  readonly checked = output<void>();

  private readonly groups = computed(() => groupRemarks(this.reading()));
  protected readonly toCheck = computed(() => this.groups().toCheck);
  protected readonly done = computed(() => this.groups().done);
  /** What is to be checked is a warning when something is missing or does not agree, and only to be looked at otherwise. */
  protected readonly tone = computed(() => (this.toCheck().some((remark) => remark.severity === 'warning') ? 'warning' : 'info'));
  protected readonly text = remarkText;
}
