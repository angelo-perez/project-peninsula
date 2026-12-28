import { describe, expect, it } from 'vitest';
import { ISLAND_SIZES, LOOKS, PILLS, readAppearance } from './appearance';

describe('readAppearance', () => {
  it('keeps every known look', () => {
    for (const look of LOOKS) expect(readAppearance({ look })).toEqual({ look, size: 'normal', pill: 'full' });
  });

  it('keeps every known size', () => {
    for (const size of ISLAND_SIZES) expect(readAppearance({ size })).toEqual({ look: 'capsule', size, pill: 'full' });
  });

  it('keeps every known pill', () => {
    for (const pill of PILLS) expect(readAppearance({ pill })).toEqual({ look: 'capsule', size: 'normal', pill });
  });

  it('reads anything unknown as the default', () => {
    for (const payload of [undefined, null, {}, { look: 'triangle', size: 'huge', pill: 'tiny' }, { look: 3, size: 1, pill: true }]) {
      expect(readAppearance(payload)).toEqual({ look: 'capsule', size: 'normal', pill: 'full' });
    }
  });
});
