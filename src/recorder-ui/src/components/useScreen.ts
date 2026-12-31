import { useEffect, useState } from 'react';

export const screens = ['icd', 'record', 'recordings'] as const;
export type Screen = (typeof screens)[number];

const fromHash = (): Screen => screens.find((s) => window.location.hash === `#/${s}`) ?? 'icd';

/** The hash of the URL keeps the screen after a reload. */
export function useScreen(): [Screen, (screen: Screen) => void] {
  const [screen, setScreen] = useState(fromHash);

  useEffect(() => {
    const read = () => setScreen(fromHash());
    window.addEventListener('hashchange', read);
    return () => window.removeEventListener('hashchange', read);
  }, []);

  return [
    screen,
    (next) => {
      window.location.hash = `#/${next}`;
      setScreen(next);
    },
  ];
}
