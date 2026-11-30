import { describe, expect, it } from 'vitest';
import { accentCss, dominantAccent, rgbToHsl } from './accent';

/** Builds RGBA pixels from [r, g, b, a?] tuples. */
const pixels = (...colours: [number, number, number, number?][]): number[] =>
  colours.flatMap(([r, g, b, a = 255]) => [r, g, b, a]);

describe('rgbToHsl', () => {
  it('maps the primary colours to their hues', () => {
    expect(rgbToHsl(255, 0, 0).h).toBeCloseTo(0);
    expect(rgbToHsl(0, 255, 0).h).toBeCloseTo(120);
    expect(rgbToHsl(0, 0, 255).h).toBeCloseTo(240);
  });

  it('has no saturation for greys', () => {
    expect(rgbToHsl(128, 128, 128)).toMatchObject({ h: 0, s: 0 });
  });
});

describe('dominantAccent', () => {
  it('finds the colour of a flat red image', () => {
    const accent = dominantAccent(pixels([220, 30, 30], [220, 30, 30], [220, 30, 30]))!;
    expect(accent.h).toBeCloseTo(0, 0);
    expect(accent.s).toBeGreaterThan(0.6);
  });

  it('prefers the colourful part of a mostly grey image', () => {
    const grey: [number, number, number] = [120, 120, 120];
    const blue: [number, number, number] = [30, 80, 220];
    const accent = dominantAccent(pixels(grey, grey, grey, grey, grey, grey, blue, blue))!;
    expect(accent.h).toBeGreaterThan(210);
    expect(accent.h).toBeLessThan(235);
  });

  it('averages hues across the 0/360 seam instead of landing on cyan', () => {
    const accent = dominantAccent(pixels([220, 30, 60], [220, 60, 30]))!;
    const distanceFromRed = Math.min(accent.h, 360 - accent.h);
    expect(distanceFromRed).toBeLessThan(20);
  });

  it('gives nothing for black, white or grey art', () => {
    expect(dominantAccent(pixels([0, 0, 0], [0, 0, 0]))).toBeNull();
    expect(dominantAccent(pixels([255, 255, 255], [250, 250, 250]))).toBeNull();
    expect(dominantAccent(pixels([128, 128, 128]))).toBeNull();
  });

  it('ignores transparent pixels', () => {
    expect(dominantAccent(pixels([220, 30, 30, 0], [220, 30, 30, 10]))).toBeNull();
    const accent = dominantAccent(pixels([220, 30, 30, 0], [30, 80, 220, 255]))!;
    expect(accent.h).toBeGreaterThan(200);
  });

  it('gives nothing for an empty image', () => {
    expect(dominantAccent([])).toBeNull();
  });
});

describe('accentCss', () => {
  it('lifts a dark, dull colour into a readable band', () => {
    expect(accentCss({ h: 220, s: 0.2, l: 0.1 })).toBe('hsl(220 50% 58%)');
  });

  it('pulls down a washed-out pastel and keeps its hue', () => {
    expect(accentCss({ h: 10, s: 1, l: 0.95 })).toBe('hsl(10 90% 72%)');
  });

  it('leaves a good colour alone', () => {
    expect(accentCss({ h: 150, s: 0.7, l: 0.6 })).toBe('hsl(150 70% 60%)');
  });
});
