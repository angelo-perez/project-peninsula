/** Hue 0-360, saturation and lightness 0-1. */
export interface Hsl {
  h: number;
  s: number;
  l: number;
}

export function rgbToHsl(r: number, g: number, b: number): Hsl {
  const rn = r / 255;
  const gn = g / 255;
  const bn = b / 255;
  const max = Math.max(rn, gn, bn);
  const min = Math.min(rn, gn, bn);
  const l = (max + min) / 2;
  const d = max - min;
  if (d === 0) return { h: 0, s: 0, l };

  const s = d / (1 - Math.abs(2 * l - 1));
  let h: number;
  if (max === rn) h = ((gn - bn) / d) % 6;
  else if (max === gn) h = (bn - rn) / d + 2;
  else h = (rn - gn) / d + 4;
  return { h: (h * 60 + 360) % 360, s, l };
}

/** Below this average "colourfulness" the artwork counts as grey, black or white: no accent. */
const MIN_COLOURFULNESS = 0.06;

/**
 * The dominant colour of an image, from its RGBA pixels (a small downscaled copy is plenty).
 * Pixels count in proportion to how saturated and mid-toned they are, so a mostly grey cover with a
 * red logo gives red, and flat black, white or grey art gives null (the island stays white).
 * Hues are averaged as angles, so 350 and 10 degrees meet at 0, not 180.
 */
export function dominantAccent(pixels: ArrayLike<number>): Hsl | null {
  let weightSum = 0;
  let x = 0;
  let y = 0;
  let sSum = 0;
  let lSum = 0;
  let counted = 0;

  for (let i = 0; i + 3 < pixels.length; i += 4) {
    if ((pixels[i + 3] ?? 0) < 200) continue; // see-through pixels carry no colour
    const { h, s, l } = rgbToHsl(pixels[i] ?? 0, pixels[i + 1] ?? 0, pixels[i + 2] ?? 0);
    counted++;
    const weight = s * (1 - Math.abs(2 * l - 1));
    if (weight <= 0) continue;
    const radians = (h * Math.PI) / 180;
    x += weight * Math.cos(radians);
    y += weight * Math.sin(radians);
    sSum += weight * s;
    lSum += weight * l;
    weightSum += weight;
  }

  if (counted === 0 || weightSum / counted < MIN_COLOURFULNESS) return null;
  return {
    h: ((Math.atan2(y, x) * 180) / Math.PI + 360) % 360,
    s: sSum / weightSum,
    l: lSum / weightSum,
  };
}

/**
 * A CSS colour that reads well on the dark glass: saturation and lightness are pulled into a band, so a
 * near-black cover still gives a visible accent and a pastel one is not washed out.
 */
export function accentCss({ h, s, l }: Hsl): string {
  const saturation = Math.min(0.9, Math.max(0.5, s));
  const lightness = Math.min(0.72, Math.max(0.58, l));
  return `hsl(${Math.round(h)} ${Math.round(saturation * 100)}% ${Math.round(lightness * 100)}%)`;
}

const SAMPLE_SIZE = 24;
const MAX_CACHED = 8;
const cache = new Map<string, string | null>();

/** Reads the artwork's accent colour in the browser (canvas). Resolves null on any failure; never rejects. */
export function extractAccent(dataUrl: string): Promise<string | null> {
  if (cache.has(dataUrl)) return Promise.resolve(cache.get(dataUrl) ?? null);

  return new Promise((resolve) => {
    const finish = (value: string | null): void => {
      if (cache.size >= MAX_CACHED) cache.delete(cache.keys().next().value as string);
      cache.set(dataUrl, value);
      resolve(value);
    };

    const image = new Image();
    image.onload = () => {
      try {
        const canvas = document.createElement('canvas');
        canvas.width = SAMPLE_SIZE;
        canvas.height = SAMPLE_SIZE;
        const context = canvas.getContext('2d', { willReadFrequently: true });
        if (!context) return finish(null);
        context.drawImage(image, 0, 0, SAMPLE_SIZE, SAMPLE_SIZE);
        const accent = dominantAccent(context.getImageData(0, 0, SAMPLE_SIZE, SAMPLE_SIZE).data);
        finish(accent ? accentCss(accent) : null);
      } catch {
        finish(null);
      }
    };
    image.onerror = () => finish(null);
    image.src = dataUrl;
  });
}
