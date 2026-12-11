import { Service } from '@angular/core';
import { RecordsApi } from '@erp/core/records';
import type { CreateRole, RoleDetail, RoleSummary, UpdateRole } from './role-models';

@Service()
export class RolesApi extends RecordsApi<RoleSummary, RoleDetail, CreateRole, UpdateRole> {
  constructor() {
    super('roles');
  }
}
