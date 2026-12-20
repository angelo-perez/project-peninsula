import { describe, expect, it } from 'vitest';
import { describeUpdate, type UpdateState } from './updateView';

const base: UpdateState = {
  status: 'idle',
  currentVersion: '0.2.0',
  latestVersion: null,
  notesUrl: null,
  progress: 0,
  message: null,
  supported: true,
  verification: 'checksum',
};

describe('describeUpdate', () => {
  it('waits for the host', () => {
    expect(describeUpdate(null, false)).toMatchObject({ status: 'Loading...', canCheck: false, canInstall: false });
  });

  it('explains that developer builds do not update', () => {
    const view = describeUpdate({ ...base, supported: false }, true);
    expect(view.canCheck).toBe(false);
    expect(view.status).toMatch(/not available/);
  });

  it('says when no check has happened, and whether automatic checks are on', () => {
    expect(describeUpdate(base, false)).toMatchObject({
      status: 'No check has been made yet.',
      note: 'Automatic checks are off.',
      canCheck: true,
      canInstall: false,
    });
    expect(describeUpdate(base, true).note).toBe('Looks for a new version once a day.');
  });

  it('says it is up to date after a check that found nothing newer', () => {
    expect(describeUpdate({ ...base, latestVersion: '0.2.0' }, true).status).toBe("You're up to date.");
  });

  it('offers the install of an available version and says how it is verified', () => {
    const checksum = describeUpdate({ ...base, status: 'available', latestVersion: '0.3.0' }, true);
    expect(checksum).toMatchObject({ status: 'Version 0.3.0 is available.', canInstall: true, canCheck: true });
    expect(checksum.note).toMatch(/checksum/);

    const signed = describeUpdate({ ...base, status: 'available', latestVersion: '0.3.0', verification: 'signature' }, true);
    expect(signed.note).toMatch(/signature/);
  });

  it('shows download progress as a percentage and locks the buttons', () => {
    const view = describeUpdate({ ...base, status: 'downloading', latestVersion: '0.3.0', progress: 0.426 }, true);
    expect(view).toMatchObject({ status: 'Downloading 43%', percent: 43, canCheck: false, canInstall: false });
    expect(describeUpdate({ ...base, status: 'downloading', progress: 7 }, true).percent).toBe(100);
    expect(describeUpdate({ ...base, status: 'downloading', progress: -1 }, true).percent).toBe(0);
  });

  it('locks everything while checking and installing', () => {
    expect(describeUpdate({ ...base, status: 'checking' }, true)).toMatchObject({ canCheck: false, canInstall: false });
    const installing = describeUpdate({ ...base, status: 'installing', latestVersion: '0.3.0' }, true);
    expect(installing).toMatchObject({ canCheck: false, canInstall: false });
    expect(installing.status).toMatch(/restart/);
  });

  it('shows the error and lets the user retry; a found release can still be installed', () => {
    const failed = describeUpdate({ ...base, status: 'error', message: 'The download does not match its checksum.' }, true);
    expect(failed).toMatchObject({ status: 'The download does not match its checksum.', canCheck: true, canInstall: false });
    expect(describeUpdate({ ...base, status: 'error', latestVersion: '0.3.0' }, true).canInstall).toBe(true);
    expect(describeUpdate({ ...base, status: 'error' }, true).status).toBe("Couldn't check for updates.");
  });
});
