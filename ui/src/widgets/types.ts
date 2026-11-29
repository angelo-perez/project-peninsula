import type { Bridge } from '../bridge';

export interface WidgetContext {
  bridge: Bridge;
}

/** Returned by render functions; call it to stop timers and remove listeners. */
export type Disposer = () => void;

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
  renderCompact(root: HTMLElement, context: WidgetContext): Disposer;
  renderExpanded(root: HTMLElement, context: WidgetContext): Disposer;
}
