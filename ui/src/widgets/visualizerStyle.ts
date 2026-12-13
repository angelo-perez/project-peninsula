import type { Bridge } from '../bridge';
import { patchSettings } from '../settingsWriter';
import { DEFAULT_VISUALIZER, visualizerStyleOrDefault, type VisualizerStyle } from './visualizer';

export type VisualizerStyleListener = (style: VisualizerStyle) => void;

/**
 * Which look the visualizer has (settings `visualizerStyle`). The player pill and the picker in the expanded view
 * share it, so a choice shows in the pill at once. The default shows until the saved choice has been read.
 */
export class VisualizerStyleStore {
  private current: VisualizerStyle = DEFAULT_VISUALIZER;
  private readonly listeners = new Set<VisualizerStyleListener>();
  private loading: Promise<void> | undefined;
  private chosen = false;

  constructor(private readonly bridge: Bridge) {}

  get style(): VisualizerStyle {
    return this.current;
  }

  /** Calls `listener` now and after every change. Returns an unsubscribe. */
  subscribe(listener: VisualizerStyleListener): () => void {
    void this.load();
    this.listeners.add(listener);
    listener(this.current);
    return () => {
      this.listeners.delete(listener);
    };
  }

  /** Switches look now and saves the choice in the background. */
  set(style: VisualizerStyle): void {
    this.chosen = true;
    if (style !== this.current) {
      this.current = style;
      this.listeners.forEach((listener) => listener(style));
    }
    void patchSettings(this.bridge, { visualizerStyle: style });
  }

  /** Reads the saved choice once. A choice made meanwhile wins over it. */
  private load(): Promise<void> {
    this.loading ??= this.bridge
      .request<{ visualizerStyle?: unknown } | undefined>('settings.get')
      .then((settings) => {
        if (this.chosen) return;
        const saved = visualizerStyleOrDefault(settings?.visualizerStyle);
        if (saved === this.current) return;
        this.current = saved;
        this.listeners.forEach((listener) => listener(saved));
      })
      .catch((error: unknown) => console.error('Reading the visualizer style failed', error));
    return this.loading;
  }
}

const stores = new WeakMap<Bridge, VisualizerStyleStore>();

/** The shared store for a bridge. */
export function getVisualizerStyleStore(bridge: Bridge): VisualizerStyleStore {
  let store = stores.get(bridge);
  if (!store) stores.set(bridge, (store = new VisualizerStyleStore(bridge)));
  return store;
}
