import { LOOKS, type Appearance } from '../appearance/appearance';
import { button, div, span } from '../dom';
import type { Disposer } from '../widgets/types';

export interface AppearancePageContext {
  /** Read fresh each time the page draws. */
  current(): Appearance;
  /** The user picked something: apply it to the island and save it. */
  change(next: Appearance): void;
}

const LOOK_NAMES: Record<Appearance['look'], string> = { capsule: 'Capsule', notch: 'Notch', rounded: 'Rounded' };

/** The Appearance page of the expanded island: how the island looks. Clicks only, like every page. */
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
