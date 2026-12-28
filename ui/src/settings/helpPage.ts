import type { Bridge } from '../bridge';
import { button, div, span } from '../dom';
import { getShortcutsStore } from '../shortcuts/shortcutsStore';
import { tourKeys, type TourKeys } from '../tour/tour';
import type { Disposer } from '../widgets/types';

/** The cheat sheet: what to do, and what it does. A shortcut that is not set has no row. */
export function helpRows(keys: TourKeys): Array<[how: string, does: string]> {
  const rows: Array<[string, string]> = [
    ['Middle-click the pill', 'Open or close'],
    ['Hold middle and drag', 'Move to a corner or middle'],
    ['Click elsewhere', 'Close the panel'],
    ['Scroll the panel', 'Change page'],
  ];
  if (keys.expand) rows.push([keys.expand, 'Open or close']);
  if (keys.visibility) rows.push([keys.visibility, 'Hide or show']);
  return rows;
}

/** The Help page of the expanded island: the controls on one page, and the welcome tour again. Clicks only, like every page. */
export function renderHelpPage(root: HTMLElement, bridge: Bridge, showTour: () => void): Disposer {
  const view = div('set');
  const head = div('set-head help-head', view);
  span('set-title', head).textContent = 'Help';
  span('set-hint', head).textContent = 'The tray icon has the rest.';
  const tour = button('Show the tour again', head, 'upd-button');
  tour.textContent = 'Show tour';
  tour.addEventListener('click', showTour);
  const list = div('help-list', view);
  root.replaceChildren(view);

  const stop = getShortcutsStore(bridge).subscribe((state) => {
    list.replaceChildren();
    for (const [how, does] of helpRows(tourKeys(state))) {
      span('help-how', list).textContent = how;
      span('help-does', list).textContent = does;
    }
  });

  return () => {
    stop();
    view.remove();
  };
}
