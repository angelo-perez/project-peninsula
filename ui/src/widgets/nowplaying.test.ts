import { describe, expect, it } from 'vitest';
import {
  currentPosition,
  formatTrackTime,
  fractionFromPointer,
  keyboardSeek,
  marqueeSpec,
  nextRepeat,
  nextSessionId,
  progressFraction,
  RING_CIRCUMFERENCE,
  ringOffset,
  seekSeconds,
  subtitle,
  type MediaState,
} from './nowplaying';

const track: MediaState = {
  title: 'Midnight City',
  artist: 'M83',
  sourceApp: 'Spotify',
  isPlaying: true,
  positionSeconds: 62,
  durationSeconds: 244,
  canGoNext: true,
  canGoPrevious: true,
};

describe('formatTrackTime', () => {
  it('formats minutes and seconds', () => {
    expect(formatTrackTime(0)).toBe('0:00');
    expect(formatTrackTime(7)).toBe('0:07');
    expect(formatTrackTime(187.9)).toBe('3:07');
  });

  it('adds hours for long tracks', () => {
    expect(formatTrackTime(3723)).toBe('1:02:03');
  });

  it('treats bad input as zero', () => {
    expect(formatTrackTime(-5)).toBe('0:00');
    expect(formatTrackTime(Number.NaN)).toBe('0:00');
  });
});

describe('currentPosition', () => {
  it('advances while playing', () => {
    expect(currentPosition(track, 1_000, 4_000)).toBe(65);
  });

  it('holds still while paused', () => {
    expect(currentPosition({ ...track, isPlaying: false }, 1_000, 9_000)).toBe(62);
  });

  it('never passes the end of the track', () => {
    expect(currentPosition(track, 0, 10_000_000)).toBe(244);
  });

  it('keeps counting when the length is unknown', () => {
    expect(currentPosition({ ...track, durationSeconds: 0 }, 0, 5_000)).toBe(67);
  });

  it('ignores a clock that ran backwards', () => {
    expect(currentPosition(track, 5_000, 1_000)).toBe(62);
  });
});

describe('progressFraction', () => {
  it('is the share of the track played', () => {
    expect(progressFraction(61, 244)).toBeCloseTo(0.25);
  });

  it('is zero without a length and clamps to 1', () => {
    expect(progressFraction(30, 0)).toBe(0);
    expect(progressFraction(300, 244)).toBe(1);
  });
});

describe('subtitle', () => {
  it('joins artist and app', () => {
    expect(subtitle(track)).toBe('M83 · Spotify');
  });

  it('skips missing parts', () => {
    expect(subtitle({ ...track, artist: undefined })).toBe('Spotify');
    expect(subtitle({ ...track, artist: undefined, sourceApp: undefined })).toBe('');
  });
});

describe('ringOffset', () => {
  it('draws none of the ring at 0 and all of it at 1', () => {
    expect(ringOffset(0)).toBeCloseTo(RING_CIRCUMFERENCE);
    expect(ringOffset(1)).toBe(0);
  });

  it('draws half the ring at 0.5', () => {
    expect(ringOffset(0.5)).toBeCloseTo(RING_CIRCUMFERENCE / 2);
  });

  it('clamps and survives bad input', () => {
    expect(ringOffset(2)).toBe(0);
    expect(ringOffset(-1)).toBeCloseTo(RING_CIRCUMFERENCE);
    expect(ringOffset(Number.NaN)).toBeCloseTo(RING_CIRCUMFERENCE);
  });
});

describe('marqueeSpec', () => {
  it('does not scroll a title that fits', () => {
    expect(marqueeSpec(150, 200)).toBeNull();
    expect(marqueeSpec(203, 200)).toBeNull(); // within the 4px tolerance
  });

  it('scrolls by the overflow, slower for longer titles', () => {
    const short = marqueeSpec(240, 200)!;
    const long = marqueeSpec(480, 200)!;
    expect(short.shift).toBe(40);
    expect(long.shift).toBe(280);
    expect(long.seconds).toBeGreaterThan(short.seconds);
  });
});

describe('fractionFromPointer', () => {
  it('maps a pointer position along the bar', () => {
    expect(fractionFromPointer(150, 100, 200)).toBe(0.25);
  });

  it('clamps outside the bar and survives a bar with no width', () => {
    expect(fractionFromPointer(50, 100, 200)).toBe(0);
    expect(fractionFromPointer(900, 100, 200)).toBe(1);
    expect(fractionFromPointer(150, 100, 0)).toBe(0);
  });
});

describe('seekSeconds', () => {
  it('is the fraction of the track length', () => {
    expect(seekSeconds(0.25, 200)).toBe(50);
  });

  it('clamps the fraction and handles an unknown length', () => {
    expect(seekSeconds(3, 200)).toBe(200);
    expect(seekSeconds(-1, 200)).toBe(0);
    expect(seekSeconds(0.5, 0)).toBe(0);
  });
});

describe('keyboardSeek', () => {
  it('steps five seconds either way', () => {
    expect(keyboardSeek('ArrowRight', 60, 200)).toBe(65);
    expect(keyboardSeek('ArrowLeft', 60, 200)).toBe(55);
  });

  it('jumps to the ends with Home and End', () => {
    expect(keyboardSeek('Home', 60, 200)).toBe(0);
    expect(keyboardSeek('End', 60, 200)).toBe(200);
  });

  it('stays inside the track', () => {
    expect(keyboardSeek('ArrowLeft', 2, 200)).toBe(0);
    expect(keyboardSeek('ArrowRight', 198, 200)).toBe(200);
  });

  it('ignores other keys', () => {
    expect(keyboardSeek('a', 60, 200)).toBeNull();
    expect(keyboardSeek('Enter', 60, 200)).toBeNull();
  });
});

describe('nextSessionId', () => {
  const sessions = [
    { id: 'spotify', appName: 'Spotify', isPlaying: true },
    { id: 'brave', appName: 'Brave', isPlaying: false },
    { id: 'vlc', appName: 'VLC', isPlaying: false },
  ];

  it('moves to the next player and wraps round', () => {
    expect(nextSessionId(sessions, 'spotify')).toBe('brave');
    expect(nextSessionId(sessions, 'vlc')).toBe('spotify');
  });

  it('starts from the first player when the current one is unknown', () => {
    expect(nextSessionId(sessions, undefined)).toBe('spotify');
    expect(nextSessionId(sessions, 'gone')).toBe('spotify');
  });

  it('has nowhere to go with fewer than two players', () => {
    expect(nextSessionId(undefined, 'spotify')).toBeUndefined();
    expect(nextSessionId([], 'spotify')).toBeUndefined();
    expect(nextSessionId(sessions.slice(0, 1), 'spotify')).toBeUndefined();
  });
});

describe('nextRepeat', () => {
  it('cycles none, all, one, none like the host', () => {
    expect(nextRepeat('none')).toBe('list');
    expect(nextRepeat('list')).toBe('track');
    expect(nextRepeat('track')).toBe('none');
  });
});
