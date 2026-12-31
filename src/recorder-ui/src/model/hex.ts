/** So that a line fits beside the table. */
export const bytesPerLine = 8;

export const decodeBase64 = (text: string): Uint8Array => Uint8Array.from(atob(text), (c) => c.charCodeAt(0));

export const hexByte = (value: number) => value.toString(16).padStart(2, '0').toUpperCase();

export const hexText = (base64: string) => Array.from(decodeBase64(base64), hexByte).join(' ');

export interface HexLine {
  /** Such as "00000008". */
  offset: string;
  hex: string[];
  text: string[];
}

/** Bytes that are not printable ASCII are shown as a point. */
export function hexLines(bytes: Uint8Array): HexLine[] {
  return Array.from({ length: Math.ceil(bytes.length / bytesPerLine) }, (_, line) => {
    const part = Array.from(bytes.subarray(line * bytesPerLine, (line + 1) * bytesPerLine));
    return {
      offset: (line * bytesPerLine).toString(16).toUpperCase().padStart(8, '0'),
      hex: part.map(hexByte),
      text: part.map((b) => (b >= 32 && b < 127 ? String.fromCharCode(b) : '.')),
    };
  });
}
