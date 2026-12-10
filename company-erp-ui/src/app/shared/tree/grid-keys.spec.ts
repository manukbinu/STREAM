import { GRID_PAGE, gridMove } from './grid-keys';

describe('where a key takes the focus in a grid', () => {
  const at = { row: 3, col: 2 };
  const move = (key: string, ctrl = false, from = at) => gridMove(key, ctrl, from, 20, 6);

  it('goes to the cell beside, above and below with the arrows', () => {
    expect(move('ArrowRight')).toEqual({ row: 3, col: 3 });
    expect(move('ArrowLeft')).toEqual({ row: 3, col: 1 });
    expect(move('ArrowDown')).toEqual({ row: 4, col: 2 });
    expect(move('ArrowUp')).toEqual({ row: 2, col: 2 });
  });

  it('stops at the edges instead of going round, and says there is nowhere to go', () => {
    expect(move('ArrowLeft', false, { row: 3, col: 0 })).toBeNull();
    expect(move('ArrowRight', false, { row: 3, col: 5 })).toBeNull();
    expect(move('ArrowUp', false, { row: 0, col: 2 })).toBeNull();
    expect(move('ArrowDown', false, { row: 19, col: 2 })).toBeNull();
  });

  it('goes to the ends of the row with Home and End, and of the grid with Ctrl', () => {
    expect(move('Home')).toEqual({ row: 3, col: 0 });
    expect(move('End')).toEqual({ row: 3, col: 5 });
    expect(move('Home', true)).toEqual({ row: 0, col: 0 });
    expect(move('End', true)).toEqual({ row: 19, col: 5 });
    expect(move('Home', false, { row: 3, col: 0 })).toBeNull();
  });

  it('goes a page of rows with Page Down and Page Up, as far as the grid goes', () => {
    expect(move('PageDown')).toEqual({ row: 3 + GRID_PAGE, col: 2 });
    expect(move('PageUp')).toEqual({ row: 0, col: 2 });
    expect(move('PageDown', false, { row: 15, col: 2 })).toEqual({ row: 19, col: 2 });
  });

  it('has no use for any other key, and none for a grid with nothing in it', () => {
    expect(move('a')).toBeNull();
    expect(move('Enter')).toBeNull();
    expect(gridMove('ArrowDown', false, { row: 0, col: 0 }, 0, 6)).toBeNull();
    expect(gridMove('ArrowDown', false, { row: 0, col: 0 }, 5, 0)).toBeNull();
  });
});
