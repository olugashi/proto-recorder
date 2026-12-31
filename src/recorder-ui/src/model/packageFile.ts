/**
 * Whether the user must be asked before the file is sent. The server tells a package by its first bytes, not by its
 * name, so a package with another name asks too.
 */
export function needsTrust(file: File): Promise<boolean> {
  if (!file.name.toLowerCase().endsWith('.binpb')) return Promise.resolve(true);
  return new Promise((resolve) => {
    const reader = new FileReader();
    reader.onload = () => {
      const start = new Uint8Array(reader.result as ArrayBuffer);
      resolve(start[0] === 0x50 && start[1] === 0x4b);
    };
    reader.onerror = () => resolve(true);
    reader.readAsArrayBuffer(file.slice(0, 2));
  });
}
