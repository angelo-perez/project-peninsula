import { describe, expect, it } from 'vitest';
import { PILLS } from './appearance/appearance';
import { compactPillSize, pillShape } from './compactSize';
import { SIZES, SMALL_CLOCK } from './layout';
import type { CompactSpec } from './widgets/types';

const spec: CompactSpec = {
  label: 'music',
  priority: 10,
  size: { width: 208, height: 38 },
  shapeSizes: { mini: { width: 94, height: 38 }, circle: { width: 38, height: 38 } },
  observe: () => () => {},
};

describe('pillShape', () => {
  it('is the chosen layout', () => {
    for (const chosen of PILLS) {
      expect(pillShape(chosen, undefined)).toBe(chosen);
      expect(pillShape(chosen, { urgent: false, wide: false })).toBe(chosen);
    }
  });

  it('is full while there is something to read', () => {
    for (const chosen of PILLS) {
      expect(pillShape(chosen, { urgent: true, wide: false })).toBe('full');
      expect(pillShape(chosen, { urgent: false, wide: true })).toBe('full');
    }
  });
});

describe('compactPillSize', () => {
  it('uses the widget size for the layout', () => {
    expect(compactPillSize(spec, 'full')).toEqual(spec.size);
    expect(compactPillSize(spec, 'circle')).toEqual({ width: 38, height: 38 });
  });

  it('looks as in Mini for a layout the widget does not have', () => {
    expect(compactPillSize(spec, 'wave')).toEqual({ width: 94, height: 38 });
  });

  it('sizes the clock, which has no claim of its own', () => {
    expect(compactPillSize(undefined, 'full')).toEqual(SIZES.compact);
    for (const small of PILLS.filter((shape) => shape !== 'full')) expect(compactPillSize(undefined, small)).toEqual(SMALL_CLOCK);
  });
});
