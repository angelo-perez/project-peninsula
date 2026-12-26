import { describe, expect, it, vi } from 'vitest';
import type { Bridge } from '../bridge';
import { ageLabel, ClipboardStore, oneLine, summary, type ClipboardState } from './clipboardStore';

const item = (id: string, over: Partial<ClipboardState['items'][number]> = {}): ClipboardState['items'][number] => ({
  id,
  preview: `text ${id}`,
  length: 6,
  pinned: false,
  capturedAt: '2026-01-01T09:00:00.000Z',
  ...over,
});
const state = (over: Partial<ClipboardState> = {}): ClipboardState => ({ supported: true, capturing: true, items: [], ...over });

/** A bridge that answers from a table and lets the test push events. */
function fakeBridge(answers: Record<string, unknown> = {}) {
  const handlers = new Map<string, (payload: unknown) => void>();
  const requests: { channel: string; payload: unknown }[] = [];
  const bridge: Bridge = {
    request: <T>(channel: string, payload?: unknown) => {
      requests.push({ channel, payload });
      return Promise.resolve(answers[channel] as T);
    },
    on: (channel, handler) => {
      handlers.set(channel, handler);
      return () => handlers.delete(channel);
    },
  };
  return { bridge, requests, emit: (channel: string, payload: unknown) => handlers.get(channel)?.(payload) };
}

const settle = () => new Promise((resolve) => setTimeout(resolve, 0));

describe('oneLine', () => {
  it('turns line breaks and runs of spaces into single spaces', () => {
    expect(oneLine('  first\n\n  second\tthird  ')).toBe('first second third');
  });

  it('cuts a long text with an ellipsis', () => {
    const out = oneLine('x'.repeat(300), 20);
    expect(out).toHaveLength(20);
    expect(out.endsWith('…')).toBe(true);
  });

  it('leaves a short text alone', () => {
    expect(oneLine('hello')).toBe('hello');
  });
});

describe('ageLabel', () => {
  const at = '2026-01-01T09:00:00.000Z';
  const base = Date.parse(at);

  it('says now for the first moments', () => {
    expect(ageLabel(at, base + 10_000)).toBe('now');
  });

  it('counts minutes, hours and days', () => {
    expect(ageLabel(at, base + 5 * 60_000)).toBe('5m');
    expect(ageLabel(at, base + 3 * 3_600_000 + 1000)).toBe('3h');
    expect(ageLabel(at, base + 2 * 86_400_000)).toBe('2d');
  });

  it('is empty for a time it cannot read, and never negative', () => {
    expect(ageLabel('garbage', base)).toBe('');
    expect(ageLabel(at, base - 60_000)).toBe('now');
  });
});

describe('summary', () => {
  it('describes each situation', () => {
    expect(summary(null)).toBe('Connecting…');
    expect(summary(state({ supported: false }))).toBe('Not available on this system');
    expect(summary(state({ capturing: false }))).toBe('Off');
    expect(summary(state())).toBe('Nothing copied yet');
    expect(summary(state({ items: [item('1')] }))).toBe('1 item');
    expect(summary(state({ items: [item('1'), item('2')] }))).toBe('2 items');
  });
});

describe('ClipboardStore', () => {
  it('loads the state once and shares it with every listener', async () => {
    const { bridge, requests } = fakeBridge({ 'clipboard.getState': state({ items: [item('1')] }) });
    const store = new ClipboardStore(bridge);
    const first = vi.fn();
    const second = vi.fn();

    store.subscribe(first);
    store.subscribe(second);
    await settle();

    expect(requests.filter((request) => request.channel === 'clipboard.getState')).toHaveLength(1);
    expect(first).toHaveBeenLastCalledWith(state({ items: [item('1')] }));
    expect(second).toHaveBeenLastCalledWith(state({ items: [item('1')] }));
  });

  it('follows the host events, and a late response does not undo a newer event', async () => {
    const { bridge, emit } = fakeBridge({ 'clipboard.getState': state() });
    const store = new ClipboardStore(bridge);
    const listener = vi.fn();
    store.subscribe(listener);

    emit('clipboard.changed', state({ items: [item('2')] }));
    await settle(); // the getState answer (older) arrives after the event

    expect(store.state?.items.map((entry) => entry.id)).toEqual(['2']);
  });

  it('sends commands by item id and applies the state the host answers with', async () => {
    const answer = state({ items: [item('1', { pinned: true })] });
    const { bridge, requests } = fakeBridge({ 'clipboard.pin': answer });
    const store = new ClipboardStore(bridge);

    store.pin('1', true);
    store.paste('1');
    store.copy('1');
    store.remove('1');
    store.clear();
    await settle();

    expect(requests).toEqual([
      { channel: 'clipboard.pin', payload: { id: '1', pinned: true } },
      { channel: 'clipboard.paste', payload: { id: '1' } },
      { channel: 'clipboard.copy', payload: { id: '1' } },
      { channel: 'clipboard.remove', payload: { id: '1' } },
      { channel: 'clipboard.clear', payload: undefined },
    ]);
    expect(store.state).toEqual(answer);
  });

  it('stops calling a listener after it unsubscribes', async () => {
    const { bridge, emit } = fakeBridge({ 'clipboard.getState': state() });
    const store = new ClipboardStore(bridge);
    const listener = vi.fn();
    const unsubscribe = store.subscribe(listener);
    await settle();
    listener.mockClear();

    unsubscribe();
    emit('clipboard.changed', state({ items: [item('3')] }));

    expect(listener).not.toHaveBeenCalled();
  });
});
