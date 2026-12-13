import { clockWidget } from './clock';
import { nowPlayingWidget } from './nowplaying';
import { pomodoroWidget } from './pomodoro';
import type { Widget } from './types';

/** Every widget the UI knows how to draw. Add new widgets here and in WidgetCatalog.cs. */
const ALL: readonly Widget[] = [clockWidget, nowPlayingWidget, pomodoroWidget];

/** The order widgets are stacked in the expanded island: by `expandedOrder`, otherwise as given (stable). */
export function inExpandedOrder(widgets: readonly Widget[]): Widget[] {
  return widgets
    .map((widget, index) => ({ widget, index }))
    .sort((a, b) => (a.widget.expandedOrder ?? -1) - (b.widget.expandedOrder ?? -1) || a.index - b.index)
    .map(({ widget }) => widget);
}

/** Widgets that currently have something for the compact pill, and whether each one is an urgent alert. */
export type ActiveCompact = ReadonlyMap<string, { urgent: boolean }>;

/** What the compact pill shows: one widget owns the pill, and a second may sit beside it as a small pill. */
export interface CompactLayout {
  main: Widget | undefined;
  satellite: Widget | undefined;
}

/**
 * Decides what the compact pill shows.
 *
 * Candidates are the widgets that are active and that the user has pinned to the compact pill; an urgent widget
 * (an alert) is a candidate even when unpinned. The most urgent, then highest-priority candidate owns the pill. If
 * another candidate can draw a satellite, it sits beside the pill, so music and a timer can both show. With no
 * candidates the first widget in the user's order owns the pill (the clock by default).
 */
export function pickCompactLayout(
  widgets: readonly Widget[],
  active: ActiveCompact,
  pins: ReadonlySet<string>,
): CompactLayout {
  const candidates = widgets
    .map((widget, index) => ({ widget, index, urgent: active.get(widget.id)?.urgent === true }))
    .filter(({ widget, urgent }) => widget.compact !== undefined && active.has(widget.id) && (pins.has(widget.id) || urgent))
    .sort(
      (a, b) =>
        Number(b.urgent) - Number(a.urgent) ||
        (b.widget.compact?.priority ?? 0) - (a.widget.compact?.priority ?? 0) ||
        a.index - b.index,
    )
    .map(({ widget }) => widget);

  const [main, ...rest] = candidates;
  const satellite = rest.find((widget) => widget.compact?.satellite !== undefined && widget.renderSatellite !== undefined);
  return { main: main ?? widgets[0], satellite: main ? satellite : undefined };
}

/** The widgets the user can pin to the compact pill: those that can claim it. */
export function pinnable(widgets: readonly Widget[]): Widget[] {
  return widgets.filter((widget) => widget.compact !== undefined);
}

/** Resolves the enabled widget ids (from settings) to modules, keeping the user's order. */
export function resolveWidgets(enabledIds: readonly string[]): Widget[] {
  const byId = new Map(ALL.map((w) => [w.id, w]));
  return enabledIds.flatMap((id) => {
    const widget = byId.get(id);
    return widget ? [widget] : [];
  });
}
