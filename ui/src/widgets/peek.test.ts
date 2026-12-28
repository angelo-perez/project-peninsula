import { afterEach, beforeEach, describe, expect, it, vi } from 'vitest';
import { createPeek, PEEK_MS } from './peek';

describe('createPeek', () => {
  beforeEach(() => vi.useFakeTimers());
  afterEach(() => vi.useRealTimers());

  it('peeks at something new for a while, then says so', () => {
    const onEnd = vi.fn();
    const peek = createPeek(onEnd);

    expect(peek.update('a')).toBe(true);
    vi.advanceTimersByTime(PEEK_MS - 1);
    expect(peek.update('a')).toBe(true);
    vi.advanceTimersByTime(1);

    expect(onEnd).toHaveBeenCalledOnce();
    expect(peek.update('a')).toBe(false);
  });

  it('starts over for the next thing', () => {
    const onEnd = vi.fn();
    const peek = createPeek(onEnd);

    peek.update('a');
    vi.advanceTimersByTime(PEEK_MS - 1);
    peek.update('b');
    vi.advanceTimersByTime(PEEK_MS - 1);
    expect(onEnd).not.toHaveBeenCalled();
    vi.advanceTimersByTime(1);
    expect(onEnd).toHaveBeenCalledOnce();
  });

  it('does not peek at nothing, and peeks again when the same thing comes back', () => {
    const onEnd = vi.fn();
    const peek = createPeek(onEnd);

    expect(peek.update('')).toBe(false);
    peek.update('a');
    expect(peek.update('')).toBe(false);
    vi.advanceTimersByTime(PEEK_MS);
    expect(onEnd).not.toHaveBeenCalled();
    expect(peek.update('a')).toBe(true);
  });

  it('can be stopped', () => {
    const onEnd = vi.fn();
    const peek = createPeek(onEnd);

    peek.update('a');
    peek.stop();
    vi.advanceTimersByTime(PEEK_MS);

    expect(onEnd).not.toHaveBeenCalled();
  });
});
