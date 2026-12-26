/**
 * The screen slot the island is locked to (the host's `placement.*` channels). The host moves its window into the slot; the
 * page only has to draw the pill against the matching side of that window, which `applyPlacement` does through two attributes
 * on the stage (see `.stage[data-edge]` in styles.css).
 */

/** Keep in step with `IslandPlacement` in Core. */
export const EDGES = ['top', 'bottom'] as const;
export const ALIGNMENTS = ['start', 'center', 'end'] as const;

export type Edge = (typeof EDGES)[number];
export type Align = (typeof ALIGNMENTS)[number];

export interface MonitorInfo {
  id: string;
  name: string;
  /** Physical pixels. */
  width: number;
  height: number;
  /** Display scaling: 1.5 at 150%. */
  scale: number;
  primary: boolean;
}

export interface PlacementState {
  edge: Edge;
  align: Align;
  monitorId: string | null;
  monitors: MonitorInfo[];
}

/** A host message as a state the page can trust: anything unknown is read as the default (top middle). */
export function readPlacement(payload: unknown): PlacementState {
  const value = (payload ?? {}) as Partial<PlacementState>;
  return {
    edge: EDGES.find((edge) => edge === value.edge) ?? 'top',
    align: ALIGNMENTS.find((align) => align === value.align) ?? 'center',
    monitorId: typeof value.monitorId === 'string' ? value.monitorId : null,
    monitors: Array.isArray(value.monitors) ? value.monitors : [],
  };
}

export function applyPlacement(stage: HTMLElement, payload: unknown): void {
  const { edge, align } = readPlacement(payload);
  stage.dataset.edge = edge;
  stage.dataset.align = align;
}
