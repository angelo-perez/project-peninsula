/** A widget as `widgets.list` describes it. */
export interface WidgetInfo {
  id: string;
  displayName: string;
  /** Cannot be turned off (the clock: it is the idle pill). */
  locked?: boolean;
}

/** One line of the settings list. */
export interface WidgetRow {
  id: string;
  name: string;
  enabled: boolean;
  locked: boolean;
  canMoveUp: boolean;
  canMoveDown: boolean;
}

/**
 * The list the user sees: the enabled widgets in their order (top to bottom in the expanded island), then the
 * turned-off ones in catalog order. Ids the page does not know are left out.
 */
export function rows(catalog: readonly WidgetInfo[], enabled: readonly string[]): WidgetRow[] {
  const byId = new Map(catalog.map((widget) => [widget.id, widget]));
  const order = [...new Set(enabled)].filter((id) => byId.has(id));
  const result: WidgetRow[] = [];

  order.forEach((id, index) => {
    const widget = byId.get(id)!;
    result.push({
      id,
      name: widget.displayName,
      enabled: true,
      locked: widget.locked === true,
      canMoveUp: index > 0,
      canMoveDown: index < order.length - 1,
    });
  });
  for (const widget of catalog) {
    if (order.includes(widget.id)) continue;
    result.push({ id: widget.id, name: widget.displayName, enabled: false, locked: false, canMoveUp: false, canMoveDown: false });
  }
  return result;
}

/** Turns a widget on (at the end of the order) or off. A locked widget stays on; an unknown id changes nothing. */
export function toggle(catalog: readonly WidgetInfo[], enabled: readonly string[], id: string): string[] {
  const widget = catalog.find((candidate) => candidate.id === id);
  if (!widget) return [...enabled];
  if (enabled.includes(id)) return widget.locked ? [...enabled] : enabled.filter((candidate) => candidate !== id);
  return [...enabled, id];
}

/** Moves an enabled widget up (`-1`) or down (`1`) by one place; at either end, or for a widget that is off, nothing changes. */
export function move(enabled: readonly string[], id: string, delta: -1 | 1): string[] {
  const from = enabled.indexOf(id);
  const to = from + delta;
  const next = [...enabled];
  if (from < 0 || to < 0 || to >= next.length) return next;
  [next[from], next[to]] = [next[to]!, next[from]!];
  return next;
}

/** Whether two widget lists are the same widgets in the same order. */
export function sameWidgets(a: readonly string[], b: readonly string[]): boolean {
  return a.length === b.length && a.every((id, index) => id === b[index]);
}
