export const blockSize = 100;

/** Browsers limit the height of an element, so the scrollbar stands for the rows in proportion. */
export const maxScrollHeight = 1_000_000;

export const clamp = (value: number, min: number, max: number) => Math.min(Math.max(value, min), Math.max(min, max));

/** The blocks that contain the rows from `first` to before `end`. */
export function blocksFor(first: number, end: number): number[] {
  if (end <= first) return [];
  const start = Math.floor(first / blockSize);
  return Array.from({ length: Math.floor((end - 1) / blockSize) - start + 1 }, (_, i) => start + i);
}

/** The number of rows of a block if there are so many matches. */
export const blockLength = (block: number, matches: number) => clamp(matches - block * blockSize, 0, blockSize);

export const maxFirstRow = (total: number, capacity: number) => Math.max(0, total - capacity);

export const scrollHeight = (total: number, rowHeight: number) => Math.min(total * rowHeight, maxScrollHeight);

/** The first row for a position of the scrollbar. `range` is the largest position. */
export const rowAtScroll = (position: number, range: number, maxFirst: number) =>
  range <= 0 ? 0 : Math.round(clamp(position / range, 0, 1) * maxFirst);

export const scrollAtRow = (row: number, range: number, maxFirst: number) =>
  maxFirst <= 0 ? 0 : clamp(row / maxFirst, 0, 1) * range;
