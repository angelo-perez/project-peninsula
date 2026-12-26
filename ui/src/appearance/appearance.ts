/**
 * How the island looks. It is part of the settings (`appearance`); the page draws it through `data-look` on the stage (see
 * the look rules in styles.css), and the host reads the same setting to move its window and draw the drag outlines.
 */

/** Keep in step with `IslandAppearance` in Core. */
export const LOOKS = ['capsule', 'notch', 'rounded'] as const;

export interface Appearance {
  look: (typeof LOOKS)[number];
}

/** A saved setting as an appearance the page can trust: anything unknown is read as the default (the capsule). */
export function readAppearance(payload: unknown): Appearance {
  const value = (payload ?? {}) as Partial<Appearance>;
  return { look: LOOKS.find((look) => look === value.look) ?? 'capsule' };
}

export function applyAppearance(stage: HTMLElement, appearance: Appearance): void {
  stage.dataset.look = appearance.look;
}
