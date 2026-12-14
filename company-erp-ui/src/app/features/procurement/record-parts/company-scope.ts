import type { WorkingContextStore } from '@erp/core';

/**
 * What a list of the company's own records depends on: the company, and nothing else (a unit, a product group, a manufacturer or an item belongs
 * to no branch and no period). Another company is another list; with none chosen there is nothing to ask for.
 */
export function companyScope(context: Pick<WorkingContextStore, 'selection'>): () => string | null {
  return () => {
    const companyId = context.selection().companyId;
    return companyId === null ? null : String(companyId);
  };
}
