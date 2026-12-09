import { Service, computed } from '@angular/core';
import { ErpHeaders } from '../http/api-paths';
import { EMPTY_CONTEXT, type ContextLevel, type ContextView } from './context-models';

/**
 * The working context of this browser tab. A stub for now: there are no companies yet (Stage 5), so it always says "no company yet" and
 * adds no headers. It already has the shape the real store will have, so the header bar, the request interceptor and the UI kit do not
 * change when it arrives.
 */
@Service()
export class WorkingContextStore {
  readonly view = computed<ContextView>(() => EMPTY_CONTEXT);

  /** The headers that carry the context on a request: `X-Company-Id`, `X-Branch-Id`, `X-Financial-Period-Id`, for what is chosen. */
  headers(): Readonly<Record<string, string>> {
    const { companyId, branchId, periodId } = this.view().selection;
    const headers: Record<string, string> = {};
    if (companyId !== null) {
      headers[ErpHeaders.companyId] = String(companyId);
    }
    if (branchId !== null) {
      headers[ErpHeaders.branchId] = String(branchId);
    }
    if (periodId !== null) {
      headers[ErpHeaders.financialPeriodId] = String(periodId);
    }
    return headers;
  }

  /** Chooses at one level; choosing a company resets what is below it. Nothing to choose from yet. */
  select(level: ContextLevel, id: number | null): void {
    void level;
    void id;
  }

  retry(): void {
    // Nothing to fetch yet.
  }
}
