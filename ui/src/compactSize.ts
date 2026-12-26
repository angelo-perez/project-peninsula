/**
 * How big the closed pill is. With the pill set to Mini (setting `appearance.pill`) it shows less and is narrower, except
 * while its owner has something the user should read: a new track, or a timer that just ended.
 */
import type { Appearance } from './appearance/appearance';
import { MINI_CLOCK, SIZES, type Size } from './layout';
import type { CompactSpec } from './widgets/types';

/** What the pill's owner said about itself. Undefined for the fallback (the clock), which claims nothing. */
export interface Claim {
  urgent: boolean;
  wide: boolean;
}

export function showsMini(pill: Appearance['pill'], claim: Claim | undefined): boolean {
  return pill === 'mini' && !claim?.urgent && !claim?.wide;
}

export function compactPillSize(spec: CompactSpec | undefined, mini: boolean): Size {
  if (!spec) return mini ? MINI_CLOCK : SIZES.compact;
  return (mini ? spec.miniSize : undefined) ?? spec.size;
}
