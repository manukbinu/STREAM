import { rowActionsFor } from './row-actions';

const permissions = { edit: 'x.edit', delete: 'x.delete', restore: 'x.restore' };

describe('what a row offers', () => {
  const actionsFor = rowActionsFor(permissions);
  const ids = (row: { isActive: boolean; isDeleted: boolean }, options?: Parameters<typeof actionsFor>[1]) => actionsFor({ ...row }, options).map((action) => action.id);

  it('offers View, Edit, switching off and Delete for a record that is on, the destructive one last', () => {
    expect(ids({ isActive: true, isDeleted: false })).toEqual(['view', 'edit', 'deactivate', 'delete']);
    expect(actionsFor({ isActive: true, isDeleted: false }).at(-1)).toMatchObject({ id: 'delete', tone: 'danger', permission: 'x.delete' });
  });

  it('offers switching on for a record that is off', () => {
    expect(ids({ isActive: false, isDeleted: false })).toEqual(['view', 'edit', 'activate', 'delete']);
  });

  it('offers only View and Restore for a record that is deleted, whatever else is asked', () => {
    expect(ids({ isActive: true, isDeleted: true }, { extra: [{ id: 'reset', label: 'Reset', icon: 'key-round' }] })).toEqual(['view', 'restore']);
    expect(actionsFor({ isActive: true, isDeleted: true }).at(-1)).toMatchObject({ permission: 'x.restore' });
  });

  it('offers only View for a record that cannot be changed', () => {
    expect(ids({ isActive: true, isDeleted: false }, { readOnly: true })).toEqual(['view']);
  });

  it('puts the screen\'s own actions after Edit, before switching off', () => {
    expect(ids({ isActive: true, isDeleted: false }, { extra: [{ id: 'access', label: 'Access', icon: 'users' }] })).toEqual(['view', 'edit', 'access', 'deactivate', 'delete']);
  });

  it('says why Edit is off when it is, and leaves it on otherwise', () => {
    expect(actionsFor({ isActive: true, isDeleted: false }, { editBlocked: 'A closed year cannot be changed.' })[1]).toMatchObject({ id: 'edit', disabled: 'A closed year cannot be changed.' });
    expect(actionsFor({ isActive: true, isDeleted: false })[1]).toMatchObject({ id: 'edit', disabled: false });
  });

  it('says why Delete is off when it is', () => {
    expect(actionsFor({ isActive: true, isDeleted: false }, { deleteBlocked: 'It has people assigned.' }).at(-1)).toMatchObject({ id: 'delete', disabled: 'It has people assigned.' });
  });

  it('gives the same array for the same row, and a new one for a new row', () => {
    const row = { isActive: true, isDeleted: false };

    expect(actionsFor(row)).toBe(actionsFor(row));
    expect(actionsFor({ ...row })).not.toBe(actionsFor(row));
  });
});
