import { ISLAND_SIZES, LOOKS, PILLS, type Appearance } from '../appearance/appearance';
import { button, div, span } from '../dom';
import type { Disposer } from '../widgets/types';

export interface AppearancePageContext {
  /** Read fresh each time the page draws. */
  current(): Appearance;
  /** The user picked something: apply it to the island and save it. */
  change(next: Appearance): void;
}

const LOOK_NAMES: Record<Appearance['look'], string> = { capsule: 'Capsule', notch: 'Notch', rounded: 'Rounded' };
const SIZE_NAMES: Record<Appearance['size'], string> = { small: 'Small', normal: 'Normal', large: 'Large' };
const PILL_NAMES: Record<Appearance['pill'], string> = { full: 'Full', mini: 'Mini', circle: 'Circle', disc: 'Disc', wave: 'Wave' };

/** The Appearance page of the expanded island: how the island looks, how big it is and the closed pill's layout. Clicks only, like every page. */
export function renderAppearancePage(root: HTMLElement, context: AppearancePageContext): Disposer {
  const view = div('set');
  const head = div('set-head', view);
  span('set-title', head).textContent = 'Appearance';
  span('set-hint', head).textContent = 'Changes apply at once.';
  const choices = div('ap-choices', view);
  root.replaceChildren(view);

  const draw = (): void => {
    choices.replaceChildren();
    const appearance = context.current();
    addRow(choices, 'Look', LOOKS, appearance.look, LOOK_NAMES, (look) => context.change({ ...appearance, look }));
    addRow(choices, 'Size', ISLAND_SIZES, appearance.size, SIZE_NAMES, (size) => context.change({ ...appearance, size }));
    addRow(choices, 'Pill', PILLS, appearance.pill, PILL_NAMES, (pill) => context.change({ ...appearance, pill }));
  };

  const addRow = <T extends string>(
    parent: HTMLElement,
    label: string,
    values: readonly T[],
    selected: T,
    names: Record<T, string>,
    pick: (value: T) => void,
  ): void => {
    const row = div('ap-row', parent);
    span('ap-label', row).textContent = label;
    const group = div('ap-group', row);
    group.setAttribute('role', 'group');
    group.setAttribute('aria-label', label);
    for (const value of values) {
      const option = button(`${label}: ${names[value]}`, group, value === selected ? 'ap-option on' : 'ap-option');
      option.textContent = names[value];
      option.setAttribute('aria-pressed', String(value === selected));
      option.addEventListener('click', () => {
        pick(value);
        draw();
      });
    }
  };

  draw();
  return () => view.remove();
}
