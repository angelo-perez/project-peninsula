import { clockWidget } from './clock';
import { nowPlayingWidget } from './nowplaying';
import type { Widget } from './types';

/** Every widget the UI knows how to draw. Add new widgets here and in WidgetCatalog.cs. */
const ALL: readonly Widget[] = [clockWidget, nowPlayingWidget];

/** The order widgets are stacked in the expanded island: by `expandedOrder`, otherwise as given (stable). */
export function inExpandedOrder(widgets: readonly Widget[]): Widget[] {
  return widgets
    .map((widget, index) => ({ widget, index }))
    .sort((a, b) => (a.widget.expandedOrder ?? -1) - (b.widget.expandedOrder ?? -1) || a.index - b.index)
    .map(({ widget }) => widget);
}

/** Resolves the enabled widget ids (from settings) to modules, keeping the user's order. */
export function resolveWidgets(enabledIds: readonly string[]): Widget[] {
  const byId = new Map(ALL.map((w) => [w.id, w]));
  return enabledIds.flatMap((id) => {
    const widget = byId.get(id);
    return widget ? [widget] : [];
  });
}
