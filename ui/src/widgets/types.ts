import type { Bridge } from '../bridge';
import type { Size } from '../layout';

/** Whether a view is on screen. Compact views use it to stop work nobody can see (for example listening to audio). */
export interface Visibility {
  isVisible(): boolean;
  /** Calls `listener` whenever visibility changes. Returns an unsubscribe. */
  subscribe(listener: (visible: boolean) => void): () => void;
}

export interface WidgetContext {
  bridge: Bridge;
  /** Given to compact views: false while the island is expanded or tucked away. */
  visibility?: Visibility;
}

/** Returned by render functions; call it to stop timers and remove listeners. */
export type Disposer = () => void;

/**
 * Lets a widget take over the compact pill while it has something to show (for example a track that is
 * playing). The clock is the fallback when no widget is active.
 */
export interface CompactSpec {
  /** Higher wins when several widgets are active. */
  priority: number;
  /** Size of the pill while this widget is shown. Keep in sync with the widget's CSS. */
  size: Size;
  /** Calls `setActive` whenever the widget starts or stops having something to show. */
  observe(context: WidgetContext, setActive: (active: boolean) => void): Disposer;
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
   * Position in the expanded island, lowest first. Widgets without one keep the settings order (and
   * sort before any that have one). The compact pill is unaffected: it always shows the first widget
   * in the settings order.
   */
  expandedOrder?: number;
  /** Optional: claim the compact pill while active. Without it the widget only shows when it is first. */
  compact?: CompactSpec;
  renderCompact(root: HTMLElement, context: WidgetContext): Disposer;
  renderExpanded(root: HTMLElement, context: WidgetContext): Disposer;
}
