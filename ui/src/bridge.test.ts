import { describe, expect, it, vi } from 'vitest';
import { createBridge, createMockBridge, type WebViewHost } from './bridge';

/** A fake WebView2 host that lets a test play the native side. */
function fakeHost() {
  const sent: unknown[] = [];
  let deliver: (data: unknown) => void = () => {};
  const host: WebViewHost = {
    postMessage: (m) => sent.push(m),
    addEventListener: (_type, listener) => {
      deliver = (data) => listener({ data });
    },
  };
  return { host, sent, deliver: (data: unknown) => deliver(data) };
}

describe('createBridge', () => {
  it('resolves a request with the matching response payload', async () => {
    const { host, sent, deliver } = fakeHost();
    const bridge = createBridge(host);

    const promise = bridge.request<{ ok: boolean }>('settings.get');
    const { id } = sent[0] as { id: string };
    deliver({ id, kind: 'response', channel: 'settings.get', payload: { ok: true } });

    await expect(promise).resolves.toEqual({ ok: true });
  });

  it('rejects when the host answers with an error', async () => {
    const { host, sent, deliver } = fakeHost();
    const promise = createBridge(host).request('x');
    const { id } = sent[0] as { id: string };
    deliver({ id, kind: 'response', channel: 'x', error: 'kaboom' });

    await expect(promise).rejects.toThrow('kaboom');
  });

  it('keeps concurrent requests apart by id', async () => {
    const { host, sent, deliver } = fakeHost();
    const bridge = createBridge(host);

    const a = bridge.request('a');
    const b = bridge.request('b');
    const [first, second] = sent as { id: string }[];
    deliver({ id: second!.id, kind: 'response', channel: 'b', payload: 'B' });
    deliver({ id: first!.id, kind: 'response', channel: 'a', payload: 'A' });

    await expect(Promise.all([a, b])).resolves.toEqual(['A', 'B']);
  });

  it('times out when the host never answers', async () => {
    const { host } = fakeHost();
    await expect(createBridge(host, 10).request('slow')).rejects.toThrow('timed out');
  });

  it('delivers events to subscribers until they unsubscribe', () => {
    const { host, deliver } = fakeHost();
    const bridge = createBridge(host);
    const seen: unknown[] = [];

    const off = bridge.on('host.fullscreenChanged', (p) => seen.push(p));
    deliver({ kind: 'event', channel: 'host.fullscreenChanged', payload: { active: true } });
    off();
    deliver({ kind: 'event', channel: 'host.fullscreenChanged', payload: { active: false } });

    expect(seen).toEqual([{ active: true }]);
  });

  it('ignores junk messages', () => {
    const { host, deliver } = fakeHost();
    createBridge(host);
    expect(() => {
      deliver(null);
      deliver('hello');
      deliver({ kind: 'response', id: 'unknown' });
    }).not.toThrow();
  });
});

describe('createMockBridge', () => {
  it('answers the channels the island needs on startup', async () => {
    const settings = await createMockBridge().request<{ enabledWidgets: string[] }>('settings.get');
    expect(settings.enabledWidgets).toContain('clock');
  });

  it('rejects unknown channels', async () => {
    await expect(createMockBridge().request('nope')).rejects.toThrow('nope');
  });
});

describe('createMockBridge media', () => {
  it('lets a test play the host and tells subscribers', async () => {
    const mock = createMockBridge();
    const seen: unknown[] = [];
    mock.on('media.changed', (p) => seen.push(p));

    await mock.request('media.playPause');

    expect(seen).toHaveLength(1);
    expect((seen[0] as { isPlaying: boolean }).isPlaying).toBe(false);
  });

  it('seeks only players that allow it', async () => {
    const mock = createMockBridge();
    await mock.request('media.seek', { positionSeconds: 100 });
    expect((await mock.request<{ positionSeconds: number }>('media.getState')).positionSeconds).toBe(100);

    await mock.request('media.selectSession', { sessionId: 'brave' });
    await mock.request('media.seek', { positionSeconds: 300 });
    const state = await mock.request<{ positionSeconds: number; canSeek: boolean }>('media.getState');
    expect(state.canSeek).toBe(false);
    expect(state.positionSeconds).toBe(5);
  });

  it('offers two players and switches between them', async () => {
    const mock = createMockBridge();
    const first = await mock.request<{ sessions: unknown[]; sourceApp: string }>('media.getState');
    expect(first.sessions).toHaveLength(2);

    await mock.request('media.selectSession', { sessionId: 'brave' });
    expect((await mock.request<{ sourceApp: string }>('media.getState')).sourceApp).toBe('Brave');

    await mock.request('media.selectSession', { sessionId: null });
    expect((await mock.request<{ sourceApp: string }>('media.getState')).sourceApp).toBe('Spotify');
  });
});

describe('createMockBridge spectrum', () => {
  it('streams bands only while asked, and says real bars are available', async () => {
    vi.useFakeTimers();
    try {
      const mock = createMockBridge();
      const frames: unknown[] = [];
      mock.on('media.spectrum', (p) => frames.push(p));

      const reply = await mock.request<{ available: boolean }>('media.setSpectrum', { active: true });
      vi.advanceTimersByTime(100);
      const whileOn = frames.length;
      await mock.request('media.setSpectrum', { active: false });
      vi.advanceTimersByTime(100);

      expect(reply.available).toBe(true);
      expect(whileOn).toBeGreaterThan(0);
      expect(frames).toHaveLength(whileOn);
      expect((frames[0] as { bands: number[] }).bands).toHaveLength(5);
    } finally {
      vi.useRealTimers();
    }
  });
});
