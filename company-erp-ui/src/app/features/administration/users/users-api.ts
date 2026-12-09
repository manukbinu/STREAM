import { Service } from '@angular/core';
import type { Observable } from 'rxjs';
import { RecordsApi } from '../data/records-api';
import type { CreateUser, SaveUserAccess, UpdateUser, UserAccess, UserDetail, UserSummary } from './user-models';

@Service()
export class UsersApi extends RecordsApi<UserSummary, UserDetail, CreateUser, UpdateUser> {
  constructor() {
    super('users');
  }

  /** Sets a new password the person must replace at their next sign-in; every session of theirs ends. */
  resetPassword(id: number, newPassword: string): Observable<void> {
    return this.http.post<void>(`${this.base}/${id}/reset-password`, { newPassword });
  }

  access(id: number): Observable<UserAccess> {
    return this.http.get<UserAccess>(`${this.base}/${id}/access`);
  }

  saveAccess(id: number, access: SaveUserAccess): Observable<UserAccess> {
    return this.http.put<UserAccess>(`${this.base}/${id}/access`, access);
  }
}
