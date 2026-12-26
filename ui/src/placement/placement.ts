/**
 * The screen slot the island is locked to (the host's `placement.*` channels). The user drags the island there and the host
 * moves its window into the slot; the page only has to draw the pill against the matching side of that window, which
 * `applyPlacement` does through two attributes on the stage (see `.stage[data-edge]` in styles.css). In a plain browser,
 * `__peninsulaMock.emit('placement.changed', { edge: 'bottom', align: 'end' })` shows another slot.
 */

/** Keep in step with `IslandPlacement` in Core. */
const EDGES = ['top', 'bottom'] as const;
const ALIGNMENTS = ['start', 'center', 'end'] as const;

export interface PlacementState {
  edge: (typeof EDGES)[number];
  align: (typeof ALIGNMENTS)[number];
}

/** A host message as a state the page can trust: anything unknown is read as the default (top middle). */
export function readPlacement(payload: unknown): PlacementState {
  const value = (payload ?? {}) as Partial<PlacementState>;
  return {
    edge: EDGES.find((edge) => edge === value.edge) ?? 'top',
    align: ALIGNMENTS.find((align) => align === value.align) ?? 'center',
  };
}

export function applyPlacement(stage: HTMLElement, payload: unknown): void {
  const { edge, align } = readPlacement(payload);
  stage.dataset.edge = edge;
  stage.dataset.align = align;
}
