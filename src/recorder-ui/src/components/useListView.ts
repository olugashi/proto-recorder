import { useState } from 'react';

export interface ListView {
  search: string;
  setSearch: (search: string) => void;
  collapsed: ReadonlySet<string>;
  setOpen: (id: string, open: boolean) => void;
}

/** Search and collapsed groups of a message list. They stay when the user changes the screen. */
export function useListView(): ListView {
  const [search, setSearch] = useState('');
  const [collapsed, setCollapsed] = useState<ReadonlySet<string>>(new Set<string>());
  const setOpen = (id: string, open: boolean) =>
    setCollapsed((old) => {
      const next = new Set(old);
      if (open) next.delete(id);
      else next.add(id);
      return next;
    });
  return { search, setSearch, collapsed, setOpen };
}
