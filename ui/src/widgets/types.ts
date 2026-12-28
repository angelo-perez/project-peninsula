import type { Bridge } from '../bridge';
import type { PillShape } from '../compactSize';
import type { Size } from '../layout';

/** Whether a view is on screen. Compact views use it to stop work nobody can see (for example listening to audio). */
export interface Visibility {
  isVisible(): boolean;
  /** Calls `listener` whenever visibility changes. Returns an unsubscribe. */
  subscribe(listener: (visible: boolean) => void): () => void;
}

/** The layout the closed pill has right now (see compactSize.ts). Compact views that draw differently follow it. */
export interface PillShapeSource {
  get(): PillShape;
  /** Calls `listener` whenever the shape changes. Returns an unsubscribe. */
  subscribe(listener: (shape: PillShape) => void): () => void;
}

export interface WidgetContext {
  bridge: Bridge;
  /** Given to compact views. Without it the pill is full. */
  shape?: PillShapeSource;
  /** Given to compact views: false while the island is expanded or tucked away. */
  visibility?: Visibility;
}

/** Returned by render functions; call it to stop timers and remove listeners. */
export type Disposer = () => void;

/** How a widget tells the island it has (or no longer has) something for the compact pill. */
export type SetCompactActive = (active: boolean, options?: { urgent?: boolean; wide?: boolean }) => void;

/**
 * Lets a widget take over the compact pill while it has something to show (for example a track that is
 * playing). The clock is the fallback when no widget is active.
 */
export interface CompactSpec {
  /** What to call the widget in the pin tooltip: "Show <label> in the compact pill" (for example "music"). */
  label: string;
  /** Higher wins when several widgets are active. */
  priority: number;
  /** Size of the pill while this widget is shown. Keep in sync with the widget's CSS. */
  size: Size;
  /**
   * Its sizes in the small layouts (see the `data-pill` rules in styles.css). A layout that is missing looks as Mini does,
   * and without that one `size` is used.
   */
  shapeSizes?: Partial<Record<Exclude<PillShape, 'full'>, Size>>;
  /**
   * Size of the small pill this widget draws next to another widget's pill (see `renderSatellite`). Without it
   * the widget only ever shows on its own.
   */
  satellite?: { size: Size };
  /**
   * Calls `setActive` whenever the widget starts or stops having something to show. An `urgent` widget (an alert
   * the user must notice) takes the main pill even over a higher priority, and even when the user has not pinned
   * it to the compact pill. A `wide` widget has something to read for a moment: a small pill shows in full meanwhile.
   */
  observe(context: WidgetContext, setActive: SetCompactActive): Disposer;
}

/**
 * A widget draws itself into the island in two sizes. The island only mounts the expanded view
 * while it is open, so widgets should do their ongoing work (timers, subscriptions) inside render
 * and clean up in the returned disposer.
 */
export interface Widget {
  /** Matches `WidgetDescriptor.Id` on the C# side. */
  id: string;
  /**
   * The widget the compact pill shows when no other widget has something to show (the clock). Without one the
   * first widget in the user's order does. The expanded island stacks widgets in the user's order.
   */
  fallback?: boolean;
  /** Optional: claim the compact pill while active. Without it the widget only shows when it is the fallback. */
  compact?: CompactSpec;
  renderCompact(root: HTMLElement, context: WidgetContext): Disposer;
  /** The small pill beside another widget's pill, sized by `compact.satellite`. */
  renderSatellite?(root: HTMLElement, context: WidgetContext): Disposer;
  renderExpanded(root: HTMLElement, context: WidgetContext): Disposer;
}
