import { useEffect, useRef } from 'react';

/** A file can be dropped anywhere on the window. The listeners stay, and call the current function. */
export function useFileDrop(onFile: ((file: File | undefined) => void) | null) {
  const current = useRef(onFile);
  current.current = onFile;
  const active = onFile !== null;

  useEffect(() => {
    if (!active) return;
    const carriesFiles = (e: DragEvent) => e.dataTransfer?.types.includes('Files') ?? false;
    const over = (e: DragEvent) => {
      if (carriesFiles(e)) e.preventDefault();
    };
    const drop = (e: DragEvent) => {
      if (!carriesFiles(e)) return;
      e.preventDefault();
      current.current?.(e.dataTransfer?.files[0]);
    };
    window.addEventListener('dragover', over);
    window.addEventListener('drop', drop);
    return () => {
      window.removeEventListener('dragover', over);
      window.removeEventListener('drop', drop);
    };
  }, [active]);
}
