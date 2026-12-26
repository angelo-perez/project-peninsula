/** How long a small pill stays wide to show the title of a new track. */
export const PEEK_MS = 3000;

/**
 * Says whether something new (identified by a key, empty for nothing) is still new enough to be worth showing in full.
 * `update` returns true for `ms` after the key changes; `onEnd` runs when that time is up.
 */
export function createPeek(onEnd: () => void, ms = PEEK_MS): { update(key: string): boolean; stop(): void } {
  let current = '';
  let peeking = false;
  let timer: ReturnType<typeof setTimeout> | undefined;

  return {
    update(key) {
      if (key === current) return peeking;
      current = key;
      clearTimeout(timer);
      peeking = key !== '';
      if (peeking) {
        timer = setTimeout(() => {
          peeking = false;
          onEnd();
        }, ms);
      }
      return peeking;
    },
    stop() {
      clearTimeout(timer);
    },
  };
}
