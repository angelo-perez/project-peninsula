/** Mirrors `UpdateState` in src/Peninsula.Core/Updates/UpdateService.cs (as `UpdateBridge.ToDto` sends it). */
export type UpdateStatus = 'idle' | 'checking' | 'available' | 'downloading' | 'installing' | 'error';

export interface UpdateState {
  status: UpdateStatus;
  currentVersion: string;
  latestVersion: string | null;
  notesUrl: string | null;
  /** 0 to 1 while downloading. */
  progress: number;
  message: string | null;
  /** False in developer builds, where nothing is ever checked. */
  supported: boolean;
  /** How an installer is verified before it runs: "signature" or "checksum". */
  verification: string;
}

/** What the Updates page shows for a state: texts and which buttons work. */
export interface UpdateView {
  status: string;
  note: string | null;
  canCheck: boolean;
  canInstall: boolean;
  /** 0 to 100 while downloading, otherwise null. */
  percent: number | null;
}

/** Turns the host's state (and whether daily checks are on) into the words and buttons of the Updates page. */
export function describeUpdate(state: UpdateState | null, checksOn: boolean): UpdateView {
  if (!state) return { status: 'Loading...', note: null, canCheck: false, canInstall: false, percent: null };
  if (!state.supported) {
    return {
      status: 'Updates are not available in this build.',
      note: 'Developer builds never look for updates.',
      canCheck: false,
      canInstall: false,
      percent: null,
    };
  }

  const how =
    state.verification === 'signature'
      ? 'The installer is checked against its digital signature first.'
      : 'The installer is checked against the release checksum first.';

  switch (state.status) {
    case 'checking':
      return { status: 'Checking...', note: null, canCheck: false, canInstall: false, percent: null };
    case 'available':
      return {
        status: `Version ${state.latestVersion ?? '?'} is available.`,
        note: how,
        canCheck: true,
        canInstall: true,
        percent: null,
      };
    case 'downloading': {
      const percent = Math.round(Math.min(1, Math.max(0, state.progress)) * 100);
      return { status: `Downloading ${percent}%`, note: how, canCheck: false, canInstall: false, percent };
    }
    case 'installing':
      return {
        status: 'Installing. Peninsula will restart.',
        note: null,
        canCheck: false,
        canInstall: false,
        percent: null,
      };
    case 'error':
      return {
        status: state.message ?? "Couldn't check for updates.",
        note: 'Nothing was changed.',
        canCheck: true,
        canInstall: state.latestVersion !== null,
        percent: null,
      };
    default:
      return {
        status: state.latestVersion !== null ? "You're up to date." : 'No check has been made yet.',
        note: checksOn ? 'Looks for a new version once a day.' : 'Automatic checks are off.',
        canCheck: true,
        canInstall: false,
        percent: null,
      };
  }
}
