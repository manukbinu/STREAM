import { MAKERS_IN_A_TOOLTIP, makersCell } from './item-models';

describe('makersCell', () => {
  const labels = (count: number) => Array.from({ length: count }, (_, index) => `Maker ${index + 1}`);

  it('has nothing to say of an item that has no manufacturer', () => {
    expect(makersCell([])).toEqual({ first: null, more: 0, others: '' });
  });

  it('says the one manufacturer of an item that has one, and no others', () => {
    expect(makersCell(['29010420 · Acme Fasteners'])).toEqual({ first: '29010420 · Acme Fasteners', more: 0, others: '' });
  });

  it('says the first, how many more there are, and names those that are not many, one after the other', () => {
    expect(makersCell(labels(4))).toEqual({ first: 'Maker 1', more: 3, others: 'Maker 2; Maker 3; Maker 4' });
  });

  it('names as many as the tooltip takes and no more, and does not say that it leaves any out', () => {
    const cell = makersCell(labels(1 + MAKERS_IN_A_TOOLTIP));

    expect(cell.more).toBe(MAKERS_IN_A_TOOLTIP);
    expect(cell.others.split('; ')).toHaveLength(MAKERS_IN_A_TOOLTIP);
    expect(cell.others).not.toContain('more');
  });

  it('names the next few of an item that has a hundred and more, and says how many are left out', () => {
    const cell = makersCell(labels(180));

    expect(cell.first).toBe('Maker 1');
    expect(cell.more).toBe(179);
    expect(cell.others).toBe(`${labels(180).slice(1, 1 + MAKERS_IN_A_TOOLTIP).join('; ')}; and ${179 - MAKERS_IN_A_TOOLTIP} more`);
  });

  it('keeps the order the server sent them in, and the labels as they are, a comma in a name included', () => {
    expect(makersCell(['B · Zeta, Inc.', 'A · Alpha', 'C · Beta, Ltd.'])).toEqual({ first: 'B · Zeta, Inc.', more: 2, others: 'A · Alpha; C · Beta, Ltd.' });
  });
});
