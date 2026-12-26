/** Island dimensions in CSS pixels. The native window is resized to match (see `island.setSize`). */
export interface Size {
  width: number;
  height: number;
}

export type IslandState = 'tucked' | 'compact' | 'expanded';

export const SIZES: Record<IslandState, Size> = {
  tucked: { width: 120, height: 4 },
  compact: { width: 164, height: 32 },
  // One page at a time: the pager is this tall, with the dots in the right margin. Keep in sync with `.expanded`.
  expanded: { width: 430, height: 150 },
};

/** The clock pill in every small layout: the time alone, at the full clock's height. */
export const SMALL_CLOCK: Size = { width: 88, height: 32 };

/** Height of one page of the expanded island (the whole expanded island is the pager). */
export const PAGE_HEIGHT = SIZES.expanded.height;

/** Space between the compact pill and a satellite pill beside it. Keep in sync with `.satellite` in styles.css. */
export const SATELLITE_GAP = 8;

/** Must match the CSS transition duration in styles.css. */
export const TRANSITION_MS = 240;
