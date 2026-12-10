import { HttpClient } from '@angular/common/http';
import { Service, inject } from '@angular/core';
import { API_PREFIX } from '@erp/core';
import type { Observable } from 'rxjs';
import { toHttpParams, type ListParams, type PagedResult } from './data/paged-result';
import type { EffectivePermission, PermissionCatalog, RolePermissions, RolePerson, SaveRolePermissions, SaveUserRule, UserPermissions } from './permission-models';

/**
 * The permission calls of Administration (`/api/v1/administration/...`, Stage 6): the catalog of what can be granted, what a role grants and
 * who holds it, what a person has been given or refused directly, and what a person may do in the end. Every call is its own request: a rule
 * or a person added or taken off a role is done at once and is not part of the Save of the record it is shown in.
 */
@Service()
export class PermissionsApi {
  private readonly http = inject(HttpClient);
  private readonly base = `${API_PREFIX}/administration`;

  /** Everything a permission can be given on, ordered as the menu is. */
  catalog(): Observable<PermissionCatalog> {
    return this.http.get<PermissionCatalog>(`${this.base}/permissions/catalog`);
  }

  // --- a role ---------------------------------------------------------------------------------------------------------------

  rolePermissions(roleId: number): Observable<RolePermissions> {
    return this.http.get<RolePermissions>(`${this.base}/roles/${roleId}/permissions`);
  }

  /** The grants replace what the role grants. `request.version` is the version the role was read at. */
  saveRolePermissions(roleId: number, request: SaveRolePermissions): Observable<RolePermissions> {
    return this.http.put<RolePermissions>(`${this.base}/roles/${roleId}/permissions`, request);
  }

  /** The people who hold a role: `page`, `pageSize` and `search`. */
  roleUsers(roleId: number, params: ListParams): Observable<PagedResult<RolePerson>> {
    return this.http.get<PagedResult<RolePerson>>(`${this.base}/roles/${roleId}/users`, { params: toHttpParams(params) });
  }

  /** Gives the role to a person, from the role's side. It is done already when they hold it. */
  addRoleUser(roleId: number, userId: number): Observable<unknown> {
    return this.http.post<unknown>(`${this.base}/roles/${roleId}/users`, { userId });
  }

  removeRoleUser(roleId: number, userId: number): Observable<void> {
    return this.http.delete<void>(`${this.base}/roles/${roleId}/users/${userId}`);
  }

  // --- a person -------------------------------------------------------------------------------------------------------------

  userPermissions(userId: number): Observable<UserPermissions> {
    return this.http.get<UserPermissions>(`${this.base}/users/${userId}/permissions`);
  }

  /** Adds a rule, or replaces the one the person already has on that node and action. The answer is the person's rules as they are now. */
  setUserRule(userId: number, rule: SaveUserRule): Observable<UserPermissions> {
    return this.http.post<UserPermissions>(`${this.base}/users/${userId}/permissions`, rule);
  }

  /** Takes a rule away. The answer is the person's rules as they are now. */
  removeUserRule(userId: number, ruleId: number): Observable<UserPermissions> {
    return this.http.delete<UserPermissions>(`${this.base}/users/${userId}/permissions/${ruleId}`);
  }

  /** What a person may do with each action on each page, and what decides it. */
  userEffective(userId: number): Observable<readonly EffectivePermission[]> {
    return this.http.get<readonly EffectivePermission[]>(`${this.base}/users/${userId}/effective-permissions`);
  }

  /** The same for the person who is signed in. */
  myEffective(): Observable<readonly EffectivePermission[]> {
    return this.http.get<readonly EffectivePermission[]>(`${API_PREFIX}/me/effective-permissions`);
  }
}
