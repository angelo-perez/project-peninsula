import { describe, expect, it } from 'vitest';
import { LOOKS, readAppearance } from './appearance';

describe('readAppearance', () => {
  it('keeps every known look', () => {
    for (const look of LOOKS) expect(readAppearance({ look })).toEqual({ look });
  });

  it('reads anything unknown as the capsule', () => {
    for (const payload of [undefined, null, {}, { look: 'triangle' }, { look: 3 }]) {
      expect(readAppearance(payload)).toEqual({ look: 'capsule' });
    }
  });
});
