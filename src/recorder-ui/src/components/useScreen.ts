import { useEffect, useState } from 'react';

export const screens = ['icd', 'record', 'recordings', 'replay'] as const;
export type Screen = (typeof screens)[number];

const recordingHash = '#/recordings/';

function fromHash(): { screen: Screen; recordingId: string | null } {
  const { hash } = window.location;
  if (hash.startsWith(recordingHash))
    return { screen: 'recordings', recordingId: decodeURIComponent(hash.slice(recordingHash.length)) || null };
  return { screen: screens.find((s) => hash === `#/${s}`) ?? 'icd', recordingId: null };
}

/** The hash of the URL keeps the screen, and the recording that is open, after a reload. */
export function useScreen() {
  const [place, setPlace] = useState(fromHash);

  useEffect(() => {
    const read = () => setPlace(fromHash());
    window.addEventListener('hashchange', read);
    return () => window.removeEventListener('hashchange', read);
  }, []);

  const setScreen = (screen: Screen) => {
    window.location.hash = `#/${screen}`;
    setPlace({ screen, recordingId: null });
  };
  const openRecording = (id: string) => {
    window.location.hash = `${recordingHash}${encodeURIComponent(id)}`;
    setPlace({ screen: 'recordings', recordingId: id });
  };

  return { ...place, setScreen, openRecording };
}
