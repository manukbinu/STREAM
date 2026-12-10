/** A cell of a grid: its row and its column, both from 0. */
export interface GridPoint {
  readonly row: number;
  readonly col: number;
}

/** How far Page Down and Page Up go. */
export const GRID_PAGE = 10;

/**
 * Where a key takes the focus in a grid of `rows` by `cols` cells: the arrows go to the cell beside, above or below; Home and End to the first
 * and the last of the row (with Ctrl, of the grid); Page Down and Page Up ten rows on or back. It stops at the edges rather than going round.
 * `null` is a key that is not for the grid, or one that has nowhere to go from here.
 */
export function gridMove(key: string, ctrl: boolean, at: GridPoint, rows: number, cols: number): GridPoint | null {
  if (rows <= 0 || cols <= 0) {
    return null;
  }

  const lastRow = rows - 1;
  const lastCol = cols - 1;
  let next: GridPoint;

  switch (key) {
    case 'ArrowDown':
      next = { row: at.row + 1, col: at.col };
      break;
    case 'ArrowUp':
      next = { row: at.row - 1, col: at.col };
      break;
    case 'ArrowRight':
      next = { row: at.row, col: at.col + 1 };
      break;
    case 'ArrowLeft':
      next = { row: at.row, col: at.col - 1 };
      break;
    case 'PageDown':
      next = { row: at.row + GRID_PAGE, col: at.col };
      break;
    case 'PageUp':
      next = { row: at.row - GRID_PAGE, col: at.col };
      break;
    case 'Home':
      next = ctrl ? { row: 0, col: 0 } : { row: at.row, col: 0 };
      break;
    case 'End':
      next = ctrl ? { row: lastRow, col: lastCol } : { row: at.row, col: lastCol };
      break;
    default:
      return null;
  }

  const clamped = { row: Math.min(Math.max(next.row, 0), lastRow), col: Math.min(Math.max(next.col, 0), lastCol) };
  return clamped.row === at.row && clamped.col === at.col ? null : clamped;
}
