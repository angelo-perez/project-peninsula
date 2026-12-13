import type { Bridge } from '../bridge';
import { patchSettings } from '../settingsWriter';
import { DEFAULT_VISUALIZER, visualizerStyleOrDefault, type VisualizerStyle } from './visualizer';

/** Matches `VisualizerSensitivity` in Core. */
export const SENSITIVITY = { min: 0.5, max: 2, step: 0.1, default: 1 } as const;

/** A sensitivity limited to the allowed range and to one decimal; anything that is not a number gives the default. */
export function clampSensitivity(value: unknown): number {
  if (typeof value !== 'number' || !Number.isFinite(value)) return SENSITIVITY.default;
  return Math.round(Math.min(SENSITIVITY.max, Math.max(SENSITIVITY.min, value)) * 10) / 10;
}

export type VisualizerListener = (style: VisualizerStyle, sensitivity: number) => void;

/**
 * The user's visualizer choices (settings `visualizerStyle` and `visualizerSensitivity`). The player pill and the
 * picker in the expanded view share them, so a choice shows in the pill at once. Defaults show until the saved
 * choices have been read.
 */
export class VisualizerStyleStore {
  private current: VisualizerStyle = DEFAULT_VISUALIZER;
  private level: number = SENSITIVITY.default;
  private readonly listeners = new Set<VisualizerListener>();
  private loading: Promise<void> | undefined;
  private chosen = false;
  private chosenLevel = false;

  constructor(private readonly bridge: Bridge) {}

  get style(): VisualizerStyle {
    return this.current;
  }

  get sensitivity(): number {
    return this.level;
  }

  /** Calls `listener` now and after every change. Returns an unsubscribe. */
  subscribe(listener: VisualizerListener): () => void {
    void this.load();
    this.listeners.add(listener);
    listener(this.current, this.level);
    return () => {
      this.listeners.delete(listener);
    };
  }

  /** Switches look now and saves the choice in the background. */
  set(style: VisualizerStyle): void {
    this.chosen = true;
    if (style !== this.current) {
      this.current = style;
      this.notify();
    }
    void patchSettings(this.bridge, { visualizerStyle: style });
  }

  /**
   * Changes the sensitivity now. Pass `save: false` while a slider is still being dragged and save once when it
   * is let go. The host picks the saved value up the next time the pill starts listening.
   */
  setSensitivity(value: number, save = true): void {
    const next = clampSensitivity(value);
    this.chosenLevel = true;
    if (next !== this.level) {
      this.level = next;
      this.notify();
    }
    if (save) void patchSettings(this.bridge, { visualizerSensitivity: next });
  }

  private notify(): void {
    this.listeners.forEach((listener) => listener(this.current, this.level));
  }

  /** Reads the saved choices once. A choice made meanwhile wins over the saved one. */
  private load(): Promise<void> {
    this.loading ??= this.bridge
      .request<{ visualizerStyle?: unknown; visualizerSensitivity?: unknown } | undefined>('settings.get')
      .then((settings) => {
        const style = this.chosen ? this.current : visualizerStyleOrDefault(settings?.visualizerStyle);
        const level = this.chosenLevel ? this.level : clampSensitivity(settings?.visualizerSensitivity);
        if (style === this.current && level === this.level) return;
        this.current = style;
        this.level = level;
        this.notify();
      })
      .catch((error: unknown) => console.error('Reading the visualizer settings failed', error));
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
