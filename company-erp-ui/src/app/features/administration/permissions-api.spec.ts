import { provideHttpClient } from '@angular/common/http';
import { HttpTestingController, provideHttpClientTesting } from '@angular/common/http/testing';
import { TestBed } from '@angular/core/testing';
import { afterEach, beforeEach } from 'vitest';
import { permissionCatalog } from '../../../testing/permissions';
import { ADMINISTRATION_PERMISSIONS } from './permissions';
import { PermissionsApi } from './permissions-api';

describe('PermissionsApi', () => {
  beforeEach(() => TestBed.configureTestingModule({ providers: [provideHttpClient(), provideHttpClientTesting()] }));
  afterEach(() => TestBed.inject(HttpTestingController).verify());

  const http = () => TestBed.inject(HttpTestingController);
  const api = () => TestBed.inject(PermissionsApi);

  it('reads the catalog', () => {
    let received: unknown;
    api()
      .catalog()
      .subscribe((catalog) => (received = catalog));

    const request = http().expectOne('/api/v1/administration/permissions/catalog');
    expect(request.request.method).toBe('GET');
    request.flush(permissionCatalog());
    expect((received as { nodes: unknown[] }).nodes.length).toBeGreaterThan(0);
  });

  describe('a role', () => {
    it('reads what it grants', () => {
      api().rolePermissions(7).subscribe();

      const request = http().expectOne('/api/v1/administration/roles/7/permissions');
      expect(request.request.method).toBe('GET');
      request.flush({ version: 12, system: false, grants: [{ node: 'administration', action: 'view' }], exceedsYours: false });
    });

    it('replaces what it grants with the grants and the version it was read at', () => {
      api()
        .saveRolePermissions(7, { version: 12, grants: [{ node: 'administration', action: 'view' }] })
        .subscribe();

      const request = http().expectOne('/api/v1/administration/roles/7/permissions');
      expect(request.request.method).toBe('PUT');
      expect(request.request.body).toEqual({ version: 12, grants: [{ node: 'administration', action: 'view' }] });
      request.flush({ version: 13, system: false, grants: [], exceedsYours: false });
    });

    it('lists the people who hold it, a page at a time, with what was searched for and nothing that is blank', () => {
      api().roleUsers(7, { page: 2, pageSize: 10, search: 'ada', empty: '' }).subscribe();

      const request = http().expectOne((candidate) => candidate.url === '/api/v1/administration/roles/7/users');
      expect(request.request.method).toBe('GET');
      expect(request.request.params.keys().sort()).toEqual(['page', 'pageSize', 'search']);
      expect(request.request.params.get('page')).toBe('2');
      request.flush({ items: [], page: 2, pageSize: 10, totalCount: 0, totalPages: 0, hasPrevious: true, hasNext: false });
    });

    it('gives it to a person with their id in the body, and takes it off with the id in the address', () => {
      api().addRoleUser(7, 41).subscribe();
      const add = http().expectOne('/api/v1/administration/roles/7/users');
      expect(add.request.method).toBe('POST');
      expect(add.request.body).toEqual({ userId: 41 });
      add.flush(null);

      api().removeRoleUser(7, 41).subscribe();
      const remove = http().expectOne('/api/v1/administration/roles/7/users/41');
      expect(remove.request.method).toBe('DELETE');
      remove.flush(null);
    });
  });

  describe('a person', () => {
    it('reads the rules they were given directly', () => {
      api().userPermissions(41).subscribe();

      const request = http().expectOne('/api/v1/administration/users/41/permissions');
      expect(request.request.method).toBe('GET');
      request.flush({ version: 3, rules: [] });
    });

    it('adds a rule with the node, the action, the effect and the reason', () => {
      api().setUserRule(41, { node: 'administration.basic.users.user', action: 'delete', effect: 'deny', reason: 'Left the finance team' }).subscribe();

      const request = http().expectOne('/api/v1/administration/users/41/permissions');
      expect(request.request.method).toBe('POST');
      expect(request.request.body).toEqual({ node: 'administration.basic.users.user', action: 'delete', effect: 'deny', reason: 'Left the finance team' });
      request.flush({ version: 3, rules: [] });
    });

    it('takes a rule away by its id, and is answered with the rules that are left', () => {
      let rules: unknown;
      api()
        .removeUserRule(41, 9)
        .subscribe((answer) => (rules = answer));

      const request = http().expectOne('/api/v1/administration/users/41/permissions/9');
      expect(request.request.method).toBe('DELETE');
      request.flush({ version: 3, rules: [{ id: 10, node: 'administration', action: 'view', effect: 'grant', reason: null }] });
      expect((rules as { rules: unknown[] }).rules).toHaveLength(1);
    });

    it('reads what they may do in the end, and the same for the person who is signed in', () => {
      api().userEffective(41).subscribe();
      const theirs = http().expectOne('/api/v1/administration/users/41/effective-permissions');
      expect(theirs.request.method).toBe('GET');
      theirs.flush([]);

      api().myEffective().subscribe();
      const mine = http().expectOne('/api/v1/me/effective-permissions');
      expect(mine.request.method).toBe('GET');
      mine.flush([]);
    });
  });

  it('has the permission codes of the role matrix and the access screens, as the server writes them', () => {
    expect(ADMINISTRATION_PERMISSIONS.rolePermissions).toEqual({
      view: 'administration.basic.roles.permissions.view',
      edit: 'administration.basic.roles.permissions.edit',
    });
    expect(ADMINISTRATION_PERMISSIONS.userAccess).toEqual({
      view: 'administration.basic.users.access.view',
      edit: 'administration.basic.users.access.edit',
    });
  });
});
