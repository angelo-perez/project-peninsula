/** Island dimensions in CSS pixels. The native window is resized to match (see `island.setSize`). */
export interface Size {
  width: number;
  height: number;
}

export type IslandState = 'tucked' | 'compact' | 'expanded';

export const SIZES: Record<IslandState, Size> = {
  tucked: { width: 120, height: 4 },
  compact: { width: 164, height: 32 },
  expanded: { width: 400, height: 156 },
};

/** Must match the CSS transition duration in styles.css. */
export const TRANSITION_MS = 240;
