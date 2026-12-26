import { button, div, span } from '../dom';
import type { Disposer } from '../widgets/types';
import { move, rows, toggle, type WidgetInfo } from './widgetList';

export interface SettingsPageContext {
  /** Every widget the host knows. */
  catalog: readonly WidgetInfo[];
  /** The widgets that are on, in order (the order of the pages). Read fresh each time the page draws. */
  enabled(): readonly string[];
  /** The user changed the list: save it and rebuild the island with it. */
  change(next: string[]): void;
}

/**
 * The Settings page of the expanded island: which widgets there are and in what order they appear (the order of the
 * pages, top to bottom). Version 1 has this one section; more topics become more pages. It only needs clicks: the
 * island never takes keyboard focus.
 */
export function renderSettingsPage(root: HTMLElement, context: SettingsPageContext): Disposer {
  const view = div('set');
  const head = div('set-head', view);
  span('set-title', head).textContent = 'Widgets';
  span('set-hint', head).textContent = 'Switch widgets on or off, and set their order.';
  const grid = div('set-grid', view);
  // Dragging cannot be discovered by looking at the island, so it is said here.
  span('set-hint', view).textContent = 'Hold the middle button on the island to move it.';
  root.replaceChildren(view);

  const draw = (): void => {
    grid.replaceChildren();
    for (const row of rows(context.catalog, context.enabled())) {
      const item = div(row.enabled ? 'set-row' : 'set-row off', grid);

      const toggleButton = button(row.locked ? `${row.name} is always on` : `${row.enabled ? 'Turn off' : 'Turn on'} ${row.name}`, item, 'set-switch');
      toggleButton.setAttribute('role', 'switch');
      toggleButton.setAttribute('aria-checked', String(row.enabled));
      toggleButton.disabled = row.locked;
      toggleButton.append(span('set-knob'));
      toggleButton.addEventListener('click', () => context.change(toggle(context.catalog, context.enabled(), row.id)));

      span('set-name', item).textContent = row.name;

      const moves = div('set-moves', item);
      for (const [label, delta, glyph, allowed] of [
        ['earlier', -1, '‹', row.canMoveUp],
        ['later', 1, '›', row.canMoveDown],
      ] as const) {
        const moveButton = button(`Move ${row.name} ${label}`, moves, 'set-move');
        moveButton.textContent = glyph;
        moveButton.disabled = !allowed;
        moveButton.addEventListener('click', () => context.change(move(context.enabled(), row.id, delta)));
      }
    }
  };
  draw();

  return () => view.remove();
}
