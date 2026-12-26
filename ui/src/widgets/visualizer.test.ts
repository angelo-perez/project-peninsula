import { describe, expect, it } from 'vitest';
import {
  DEFAULT_VISUALIZER,
  drawVisualizer,
  FLAT_LEVELS,
  interpLevel,
  softLevel,
  isVisualizerStyle,
  paintShapes,
  shapeReach,
  simLevels,
  smoothLevels,
  STILL_LEVELS,
  VISUALIZER_SIZE,
  barShapes,
  ringStyle,
  VISUALIZER_STYLES,
  visualizerShapes,
  visualizerStyleOrDefault,
  type PaintContext,
  type VisualizerStyle,
} from './visualizer';

const IDS = VISUALIZER_STYLES.map((style) => style.id);
const FULL = [1, 1, 1, 1, 1];

describe('visualizer styles', () => {
  it('offers the six looks, framed bars first and by default', () => {
    expect(IDS).toEqual(['framed', 'sunburst', 'segments', 'breathing', 'blob', 'dots']);
    expect(DEFAULT_VISUALIZER).toBe('framed');
    expect(VISUALIZER_STYLES.every((style) => style.label.length > 0)).toBe(true);
  });

  it('recognises known ids only and falls back to the default', () => {
    expect(isVisualizerStyle('blob')).toBe(true);
    expect(isVisualizerStyle('disco')).toBe(false);
    expect(isVisualizerStyle(undefined)).toBe(false);
    expect(visualizerStyleOrDefault('dots')).toBe('dots');
    expect(visualizerStyleOrDefault('disco')).toBe('framed');
    expect(visualizerStyleOrDefault(null)).toBe('framed');
  });
});

describe('interpLevel', () => {
  const bands = [0.9, 0.7, 0.5, 0.3, 0.1];

  it('puts the bass at the top and the treble at the bottom', () => {
    expect(interpLevel(bands, 0)).toBeCloseTo(0.9, 9);
    expect(interpLevel(bands, 180)).toBeCloseTo(0.1, 9);
  });

  it('is symmetrical left and right, and wraps round', () => {
    for (const deg of [10, 45, 90, 133, 170]) {
      expect(interpLevel(bands, 360 - deg)).toBeCloseTo(interpLevel(bands, deg), 9);
    }
    expect(interpLevel(bands, 360)).toBeCloseTo(interpLevel(bands, 0), 9);
    expect(interpLevel(bands, -90)).toBeCloseTo(interpLevel(bands, 90), 9);
  });

  it('blends between bands and survives empty or odd input', () => {
    expect(interpLevel(bands, 90)).toBeCloseTo(0.5, 9);
    expect(interpLevel([], 90)).toBe(0);
    expect(interpLevel([Number.NaN, 2], 180)).toBe(1);
  });
});

describe('spacing', () => {
  it.each(IDS)('%s never lets neighbouring shapes touch, even at full level', (id) => {
    const shapes = visualizerShapes(id, FULL);
    const discs = shapes.filter((s): s is Extract<typeof s, { kind: 'disc' }> => s.kind === 'disc');
    if (id === 'dots') {
      for (let i = 0; i < discs.length; i++) {
        const a = discs[i]!;
        const b = discs[(i + 1) % discs.length]!;
        expect(Math.hypot(a.x - b.x, a.y - b.y)).toBeGreaterThan(a.r + b.r + 1);
      }
    }
    if (id === 'sunburst') {
      // Where the rays start closest together: the chord between neighbours must exceed the stroke.
      const lines = shapes.filter((s): s is Extract<typeof s, { kind: 'line' }> => s.kind === 'line');
      const a = lines[0]!;
      const b = lines[1]!;
      expect(Math.hypot(a.x1 - b.x1, a.y1 - b.y1)).toBeGreaterThan(a.width * 1.8);
    }
    if (id === 'breathing') {
      const rings = shapes.filter((s): s is Extract<typeof s, { kind: 'ring' }> => s.kind === 'ring');
      const [echo, bass] = [rings[0]!, rings[1]!];
      expect(echo.r - echo.width / 2 - (bass.r + bass.width / 2)).toBeGreaterThan(0.8);
    }
  });
});

describe('softLevel', () => {
  const bands = [0.9, 0.7, 0.5, 0.3, 0.1];

  it('agrees with interpLevel at the bands and stays between them', () => {
    for (const deg of [0, 45, 90, 135, 180]) expect(softLevel(bands, deg)).toBeCloseTo(interpLevel(bands, deg), 9);
    const mid = softLevel(bands, 22.5);
    expect(mid).toBeLessThan(0.9);
    expect(mid).toBeGreaterThan(0.7);
  });

  it('is symmetrical and survives empty input', () => {
    expect(softLevel(bands, 300)).toBeCloseTo(softLevel(bands, 60), 9);
    expect(softLevel([], 10)).toBe(0);
  });
});

describe('visualizerShapes', () => {
  it.each(IDS)('%s stays inside the square at full level and at silence', (id) => {
    for (const levels of [FULL, FLAT_LEVELS, STILL_LEVELS]) {
      for (const t of [0, 1.3]) {
        for (const shape of visualizerShapes(id, levels, t)) {
          expect(shapeReach(shape)).toBeLessThanOrEqual(VISUALIZER_SIZE / 2);
        }
      }
    }
  });

  it.each(IDS)('%s still shows something when silent', (id) => {
    expect(visualizerShapes(id, FLAT_LEVELS).length).toBeGreaterThan(0);
  });

  it.each(IDS)('%s changes with the sound', (id) => {
    const quiet = JSON.stringify(visualizerShapes(id, FLAT_LEVELS, 0));
    const loud = JSON.stringify(visualizerShapes(id, FULL, 0));
    expect(loud).not.toBe(quiet);
  });

  it('framed bars grow with their band and keep the bass in the middle', () => {
    const bars = (levels: readonly number[]) =>
      visualizerShapes('framed', levels).filter((s): s is Extract<typeof s, { kind: 'line' }> => s.kind === 'line');
    const height = (s: { y1: number; y2: number }) => s.y2 - s.y1;

    expect(bars(FLAT_LEVELS)).toHaveLength(5);
    const bass = bars([1, 0, 0, 0, 0]);
    expect(height(bass[2]!)).toBeGreaterThan(height(bass[0]!));
    expect(height(bass[2]!)).toBeGreaterThan(height(bass[4]!));
    // Symmetrical when every band is the same.
    const even = bars(FULL);
    expect(height(even[0]!)).toBeCloseTo(height(even[4]!), 9);
  });

  it('sunburst, segments and dots are symmetrical about the vertical axis', () => {
    const levels = [0.9, 0.6, 0.4, 0.2, 0.1];
    const sunburst = visualizerShapes('sunburst', levels);
    expect(sunburst).toHaveLength(18);
    const reach = (i: number) => {
      const s = sunburst[i] as Extract<(typeof sunburst)[number], { kind: 'line' }>;
      return Math.hypot(s.x2 - VISUALIZER_SIZE / 2, s.y2 - VISUALIZER_SIZE / 2);
    };
    for (let i = 1; i < 9; i++) expect(reach(i)).toBeCloseTo(reach(18 - i), 9);

    const dots = visualizerShapes('dots', levels);
    expect(dots).toHaveLength(12);
    for (let i = 1; i < 6; i++) {
      const a = dots[i] as Extract<(typeof dots)[number], { kind: 'disc' }>;
      const b = dots[12 - i] as Extract<(typeof dots)[number], { kind: 'disc' }>;
      expect(a.r).toBeCloseTo(b.r, 9);
    }
    const arcs = visualizerShapes('segments', levels) as Array<Extract<(typeof sunburst)[number], { kind: 'arc' }>>;
    expect(arcs).toHaveLength(10);
    for (let i = 1; i < 5; i++) expect(arcs[i]!.width).toBeCloseTo(arcs[10 - i]!.width, 9);
  });

  it('breathing ring swells with the bass', () => {
    const radius = (levels: readonly number[]) => {
      const rings = visualizerShapes('breathing', levels).filter((s) => s.kind === 'ring');
      return (rings[1] as { r: number }).r;
    };
    expect(radius([1, 0, 0, 0, 0])).toBeGreaterThan(radius(FLAT_LEVELS));
  });
});

/** Records the calls the painter makes. */
function recorder() {
  const calls: string[] = [];
  const ctx = {
    clearRect: () => calls.push('clear'),
    beginPath: () => calls.push('begin'),
    moveTo: () => calls.push('move'),
    lineTo: () => calls.push('line'),
    arc: () => calls.push('arc'),
    closePath: () => calls.push('close'),
    stroke: () => calls.push('stroke'),
    fill: () => calls.push('fill'),
    lineWidth: 1,
    lineCap: 'butt',
    lineJoin: 'miter',
    strokeStyle: '',
    fillStyle: '',
    globalAlpha: 1,
  } as unknown as PaintContext;
  return { ctx, calls };
}

describe('drawing', () => {
  it.each(IDS)('%s clears the square, draws, and leaves full opacity', (id) => {
    const { ctx, calls } = recorder();
    drawVisualizer(ctx, id as VisualizerStyle, simLevels(1.2), 1.2, '#ff8800');

    expect(calls[0]).toBe('clear');
    expect(calls.some((call) => call === 'stroke' || call === 'fill')).toBe(true);
    expect(ctx.globalAlpha).toBe(1);
    expect(ctx.strokeStyle).toBe('#ff8800');
    expect(ctx.fillStyle).toBe('#ff8800');
  });

  it('draws nothing but the clear for an empty list', () => {
    const { ctx, calls } = recorder();
    paintShapes(ctx, [], '#fff');
    expect(calls).toEqual(['clear']);
  });
});

describe('smoothLevels', () => {
  it('rises faster than it falls', () => {
    const up = smoothLevels([0], [1], 1 / 30)[0]!;
    const down = smoothLevels([1], [0], 1 / 30)[0]!;
    expect(up).toBeGreaterThan(1 - down);
  });

  it('reaches the target given time and never leaves 0..1', () => {
    expect(smoothLevels([0.2], [0.8], 5)[0]).toBeCloseTo(0.8, 3);
    expect(smoothLevels([0.5], [3], 1)[0]).toBeLessThanOrEqual(1);
    expect(smoothLevels([0.5], [-3], 1)[0]).toBeGreaterThanOrEqual(0);
  });

  it('does not move with no time passing, and ignores bad time', () => {
    expect(smoothLevels([0.3], [0.9], 0)).toEqual([0.3]);
    expect(smoothLevels([0.3], [0.9], Number.NaN)).toEqual([0.3]);
    expect(smoothLevels([], [0.4, 0.6], 1)).toHaveLength(2);
  });
});

describe('simLevels', () => {
  it('gives five levels between 0 and 1 and is repeatable', () => {
    for (let t = 0; t < 20; t += 0.37) {
      const levels = simLevels(t);
      expect(levels).toHaveLength(5);
      levels.forEach((level) => {
        expect(level).toBeGreaterThanOrEqual(0);
        expect(level).toBeLessThanOrEqual(1);
      });
    }
    expect(simLevels(3.3)).toEqual(simLevels(3.3));
  });

  it('moves over time', () => {
    expect(simLevels(0.1)).not.toEqual(simLevels(0.35));
  });
});

describe('barShapes', () => {
  const boxes = [
    { count: 16, width: 84, height: 20 },
  ];

  it('keeps every bar inside its box, however loud', () => {
    for (const { count, width, height } of boxes) {
      for (let t = 0; t < 3; t += 0.1) {
        const bars = barShapes([1, 1, 1, 1, 1], count, width, height, t);
        expect(bars).toHaveLength(count);
        for (const bar of bars) {
          if (bar.kind !== 'line') throw new Error('not a bar');
          expect(bar.x1 - bar.width / 2).toBeGreaterThanOrEqual(0);
          expect(bar.x1 + bar.width / 2).toBeLessThanOrEqual(width);
          expect(bar.y1 - bar.width / 2).toBeGreaterThanOrEqual(-1e-9);
          expect(bar.y2 + bar.width / 2).toBeLessThanOrEqual(height + 1e-9);
        }
      }
    }
  });

  it('rests flat and rises with the sound', () => {
    const heights = (level: number) =>
      barShapes([level, level, level, level, level], 16, 84, 18, 1).map((bar) =>
        bar.kind === 'line' ? bar.y2 - bar.y1 : 0,
      );
    expect(new Set(heights(0).map((h) => h.toFixed(3))).size).toBe(1);
    heights(0.8).forEach((h, i) => expect(h).toBeGreaterThan(heights(0)[i] ?? 0));
  });
});

describe('ringStyle', () => {
  it('swaps the framed bars, which have no empty middle, for the sunburst', () => {
    expect(ringStyle('framed')).toBe('sunburst');
    expect(ringStyle('blob')).toBe('blob');
  });
});
