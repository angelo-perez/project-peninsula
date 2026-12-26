/**
 * The shape and size of the closed pill. The user picks a layout (setting `appearance.pill`): the full pill, or one that
 * shows less. Whatever the choice, the pill is full while its owner has something to read: a new track, or a timer that
 * just ended.
 */
import type { Appearance } from './appearance/appearance';
import { SIZES, SMALL_CLOCK, type Size } from './layout';
import type { CompactSpec } from './widgets/types';

export type PillShape = Appearance['pill'];

/** What the pill's owner said about itself. Undefined for the fallback (the clock), which claims nothing. */
export interface Claim {
  urgent: boolean;
  wide: boolean;
}

export function pillShape(chosen: PillShape, claim: Claim | undefined): PillShape {
  return claim?.urgent || claim?.wide ? 'full' : chosen;
}

/** The main pill. A widget without a size of its own for a layout looks as it does in Mini; the clock always does. */
export function compactPillSize(spec: CompactSpec | undefined, shape: PillShape): Size {
  if (shape === 'full') return spec?.size ?? SIZES.compact;
  if (!spec) return SMALL_CLOCK;
  return spec.shapeSizes?.[shape] ?? spec.shapeSizes?.mini ?? spec.size;
}
