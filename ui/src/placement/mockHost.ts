import { ALIGNMENTS, EDGES, type MonitorInfo, type PlacementState } from './placement';

const STORAGE_KEY = 'peninsula.mockPlacement';

const MONITORS: MonitorInfo[] = [
  { id: 'mock-1', name: 'Display 1', width: 2560, height: 1440, scale: 1.5, primary: true },
  { id: 'mock-2', name: 'Display 2', width: 1920, height: 1080, scale: 1, primary: false },
];

/** Stand-in for the host's placement channels in a plain browser: the browser window plays the part of the screen. */
export function createMockPlacement(emit: (channel: string, payload?: unknown) => void, storage: Storage | undefined) {
  let saved: Pick<PlacementState, 'edge' | 'align' | 'monitorId'> = { edge: 'top', align: 'center', monitorId: 'mock-1' };
  try {
    saved = { ...saved, ...(JSON.parse(storage?.getItem(STORAGE_KEY) ?? '{}') as object) };
  } catch {
    // A damaged entry just means the default slot.
  }

  const state = (): PlacementState => ({ ...saved, monitors: MONITORS });

  return {
    handlers: {
      'placement.getState': () => state(),
      'placement.set': (payload: unknown) => {
        const next = (payload ?? {}) as Partial<PlacementState>;
        saved = {
          edge: EDGES.find((edge) => edge === next.edge) ?? saved.edge,
          align: ALIGNMENTS.find((align) => align === next.align) ?? saved.align,
          monitorId: MONITORS.find((monitor) => monitor.id === next.monitorId)?.id ?? saved.monitorId,
        };
        storage?.setItem(STORAGE_KEY, JSON.stringify(saved));
        emit('placement.changed', state());
        return state();
      },
    } satisfies Record<string, (payload: unknown) => unknown>,
  };
}
