import { clockWidget } from './clock';
import { nowPlayingWidget } from './nowplaying';
import type { Widget } from './types';

/** Every widget the UI knows how to draw. Add new widgets here and in WidgetCatalog.cs. */
const ALL: readonly Widget[] = [clockWidget, nowPlayingWidget];

/** Resolves the enabled widget ids (from settings) to modules, keeping the user's order. */
export function resolveWidgets(enabledIds: readonly string[]): Widget[] {
  const byId = new Map(ALL.map((w) => [w.id, w]));
  return enabledIds.flatMap((id) => {
    const widget = byId.get(id);
    return widget ? [widget] : [];
  });
}
