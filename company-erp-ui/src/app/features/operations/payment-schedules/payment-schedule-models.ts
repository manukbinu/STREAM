/** A payment schedule as the API sends it: a row of the list and the record itself. */
export interface PaymentSchedule {
  readonly id: number;
  readonly name: string;
  readonly shortName: string;
  readonly days: number;
  readonly isActive: boolean;
  readonly isDeleted: boolean;
  readonly branchId: number;
  readonly branchName: string;
  readonly version: number;
}

export interface PaymentScheduleInput {
  readonly name: string;
  readonly shortName: string;
  readonly days: number;
  readonly isActive: boolean;
}

/** A payment schedule as a dropdown needs it. */
export interface PaymentScheduleOption {
  readonly id: number;
  readonly name: string;
  readonly shortName: string;
  readonly days: number;
}
