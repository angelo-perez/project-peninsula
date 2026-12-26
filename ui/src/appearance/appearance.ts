/**
 * How the island looks, how big it is and the closed pill's layout. It is part of the settings (`appearance`). The page draws the look through
 * `data-look` on the stage (see the look rules in styles.css); the size is the host's job, which zooms the whole page, so it
 * cannot be seen in a plain browser. The host also reads the setting to move its window and draw the drag outlines.
 */

/** Keep in step with `IslandAppearance` in Core. */
export const LOOKS = ['capsule', 'notch', 'rounded'] as const;

export const ISLAND_SIZES = ['small', 'normal', 'large'] as const;

export const PILLS = ['full', 'mini', 'circle', 'disc', 'wave'] as const;

export interface Appearance {
  look: (typeof LOOKS)[number];
  size: (typeof ISLAND_SIZES)[number];
  pill: (typeof PILLS)[number];
}

/** A saved setting as an appearance the page can trust: anything unknown is read as the default (capsule, normal, full). */
export function readAppearance(payload: unknown): Appearance {
  const value = (payload ?? {}) as Partial<Appearance>;
  return {
    look: LOOKS.find((look) => look === value.look) ?? 'capsule',
    size: ISLAND_SIZES.find((size) => size === value.size) ?? 'normal',
    pill: PILLS.find((pill) => pill === value.pill) ?? 'full',
  };
}

export function applyAppearance(stage: HTMLElement, appearance: Appearance): void {
  stage.dataset.look = appearance.look;
}
