import { describe, expect, it } from 'vitest';
import { helpRows } from './helpPage';

describe('helpRows', () => {
  it('lists the shortcuts that work after the mouse controls', () => {
    const rows = helpRows({ expand: 'Win+Alt+O', visibility: 'Win+Alt+P' });
    expect(rows).toHaveLength(6);
    expect(rows.slice(4)).toEqual([
      ['Win+Alt+O', 'Open or close'],
      ['Win+Alt+P', 'Hide or show'],
    ]);
  });

  it('has only the mouse controls when no shortcut is set', () => {
    expect(helpRows({})).toHaveLength(4);
  });
});
