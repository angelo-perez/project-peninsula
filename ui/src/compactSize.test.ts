import { describe, expect, it } from 'vitest';
import { compactPillSize, showsMini } from './compactSize';
import { MINI_CLOCK, SIZES } from './layout';
import type { CompactSpec } from './widgets/types';

const spec: CompactSpec = {
  label: 'music',
  priority: 10,
  size: { width: 208, height: 38 },
  miniSize: { width: 88, height: 38 },
  observe: () => () => {},
};

describe('showsMini', () => {
  it('is never mini when the pill is set to Full', () => {
    expect(showsMini('full', undefined)).toBe(false);
    expect(showsMini('full', { urgent: false, wide: false })).toBe(false);
  });

  it('widens a Mini pill while there is something to read', () => {
    expect(showsMini('mini', undefined)).toBe(true);
    expect(showsMini('mini', { urgent: false, wide: false })).toBe(true);
    expect(showsMini('mini', { urgent: true, wide: false })).toBe(false);
    expect(showsMini('mini', { urgent: false, wide: true })).toBe(false);
  });
});

describe('compactPillSize', () => {
  it('uses the widget size, or its mini size', () => {
    expect(compactPillSize(spec, false)).toEqual(spec.size);
    expect(compactPillSize(spec, true)).toEqual(spec.miniSize);
  });

  it('keeps the size of a widget that has no mini one', () => {
    expect(compactPillSize({ ...spec, miniSize: undefined }, true)).toEqual(spec.size);
  });

  it('sizes the clock, which has no claim of its own', () => {
    expect(compactPillSize(undefined, false)).toEqual(SIZES.compact);
    expect(compactPillSize(undefined, true)).toEqual(MINI_CLOCK);
  });
});
