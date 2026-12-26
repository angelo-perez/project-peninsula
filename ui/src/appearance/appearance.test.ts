import { describe, expect, it } from 'vitest';
import { ISLAND_SIZES, LOOKS, readAppearance } from './appearance';

describe('readAppearance', () => {
  it('keeps every known look', () => {
    for (const look of LOOKS) expect(readAppearance({ look })).toEqual({ look, size: 'normal' });
  });

  it('keeps every known size', () => {
    for (const size of ISLAND_SIZES) expect(readAppearance({ size })).toEqual({ look: 'capsule', size });
  });

  it('reads anything unknown as the default', () => {
    for (const payload of [undefined, null, {}, { look: 'triangle', size: 'huge' }, { look: 3, size: 1 }]) {
      expect(readAppearance(payload)).toEqual({ look: 'capsule', size: 'normal' });
    }
  });
});
