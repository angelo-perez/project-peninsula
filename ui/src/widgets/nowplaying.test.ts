import { describe, expect, it } from 'vitest';
import { currentPosition, formatTrackTime, progressFraction, subtitle, type MediaState } from './nowplaying';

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
