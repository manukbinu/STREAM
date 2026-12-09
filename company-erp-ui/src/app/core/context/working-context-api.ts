import { HttpClient, HttpParams } from '@angular/common/http';
import { Service, inject } from '@angular/core';
import type { Observable } from 'rxjs';
import { API_PREFIX } from '../http/api-paths';
import type { PeriodStatus } from './context-models';

/** A company, branch or year the working context points at, as the API names it. */
export interface ContextRef {
  readonly id: number;
  readonly code: string;
  readonly name: string;
}

/**
 * The status of a period as the API writes it: the name of the enum, with a capital ("Open"). The store reads either spelling and keeps the
 * application's own (`PeriodStatus`, "open"), so a screen never meets the other.
 */
export type PeriodStatusWire = PeriodStatus | Capitalize<PeriodStatus>;

/** A financial period as the context lists it: its year, its first and last day (`yyyy-MM-dd`) and where it is in its life cycle. */
export interface PeriodRef extends ContextRef {
  readonly yearId: number;
  readonly startDate: string;
  readonly endDate: string;
  readonly status: PeriodStatusWire;
}

export type ContextPart = 'company' | 'branch' | 'financialPeriod';

/** `GET` and `PUT /api/v1/me/working-context`: what the person is working in, what is still to choose, and which companies they may choose from. */
export interface WorkingContextResponse {
  readonly current: {
    readonly company: ContextRef | null;
    readonly branch: ContextRef | null;
    readonly financialYear: ContextRef | null;
    readonly financialPeriod: PeriodRef | null;
  };
  readonly missing: readonly ContextPart[];
  readonly companies: readonly ContextRef[];
}

/** `GET /api/v1/me/working-context/options?companyId=`: what can be chosen inside one company. */
export interface ContextOptionsResponse {
  readonly company: ContextRef;
  readonly branches: readonly ContextRef[];
  readonly years: readonly ContextRef[];
  readonly periods: readonly PeriodRef[];
}

/** What the person chose; the branch and period may be left to the server's rule (the one remembered, the default, the only one). */
export interface ContextChoice {
  readonly companyId: number;
  readonly branchId?: number | null;
  readonly financialPeriodId?: number | null;
}

/**
 * The three calls of the working context. They need no context themselves (`isContextFreeUrl`), so a context that has gone stale can always be
 * repaired by asking again.
 */
@Service()
export class WorkingContextApi {
  private readonly http = inject(HttpClient);
  private readonly base = `${API_PREFIX}/me/working-context`;

  /** What the person last worked in, resolved against what they may use today. */
  current(): Observable<WorkingContextResponse> {
    return this.http.get<WorkingContextResponse>(this.base);
  }

  options(companyId: number): Observable<ContextOptionsResponse> {
    return this.http.get<ContextOptionsResponse>(`${this.base}/options`, { params: new HttpParams().set('companyId', companyId) });
  }

  /** Validates the choice, remembers it for next time and answers with the context it resolved to. */
  choose(choice: ContextChoice): Observable<WorkingContextResponse> {
    const body: Record<string, number> = { companyId: choice.companyId };
    if (choice.branchId != null) {
      body['branchId'] = choice.branchId;
    }
    if (choice.financialPeriodId != null) {
      body['financialPeriodId'] = choice.financialPeriodId;
    }
    return this.http.put<WorkingContextResponse>(this.base, body);
  }
}
