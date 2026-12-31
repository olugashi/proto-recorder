import Box from '@mui/material/Box';
import Menu from '@mui/material/Menu';
import MenuItem from '@mui/material/MenuItem';
import Tooltip from '@mui/material/Tooltip';
import Typography from '@mui/material/Typography';
import { useState } from 'react';
import type { Icd } from '../../api/types';
import { comparison, numberPattern } from '../../model/condition';
import { childLimit, valueRows, type ValueRow } from '../../model/content';
import { monoFont } from '../../theme';
import { texts } from '../../texts';
import { Tree } from '../Tree';

export interface ValueActions {
  onFilter: (condition: string) => void;
  onColumn: (path: string) => void;
}

interface Props extends ValueActions {
  label: string;
  icd: Icd | null;
  typeName: string | null;
  value: object;
  /** The name in front of the keys, such as `$property`. */
  base: string;
  /** A level whose values cannot be columns. */
  noColumns?: boolean;
}

/** The entries of the menu of a value. */
function actions(row: ValueRow, { onFilter, onColumn, noColumns }: Props): [string, () => void][] {
  const { path, value } = row;
  if (path === null) return [];
  const result: [string, () => void][] = [];
  if (value !== null && value !== undefined) {
    for (const [label, operator] of [
      [texts.showOnly, '=='],
      [texts.hideValue, '!='],
    ] as const) {
      const condition = comparison(path, operator, value);
      if (condition) result.push([label, () => onFilter(condition)]);
    }
  }
  if (!noColumns) result.push([texts.addColumn, () => onColumn(path)]);
  return result;
}

/** Values as a tree. A click on a value offers to filter by it. */
export function ValueTree(props: Props) {
  const { label, icd, typeName, value, base } = props;
  const [toggled, setToggled] = useState<ReadonlySet<string>>(new Set<string>());
  const [menu, setMenu] = useState<{ row: ValueRow; anchor: HTMLElement } | null>(null);
  const rows = valueRows(icd, typeName, value, base, toggled);
  const open = (row: ValueRow, anchor: HTMLElement) => {
    if (row.value !== undefined && actions(row, props).length > 0) setMenu({ row, anchor });
  };

  return (
    <>
      <Tree
        label={label}
        rows={rows}
        onOpen={open}
        onToggle={(row, expand) => {
          // A row is in the set if it differs from how it was at first.
          if (expand === row.expanded) return;
          setToggled((old) => {
            const next = new Set(old);
            if (!next.delete(row.id)) next.add(row.id);
            return next;
          });
        }}
      >
        {(row) => {
          const text =
            row.value === undefined
              ? row.count === undefined
                ? ''
                : texts.items(row.count)
              : row.value === null
                ? texts.noValue
                : typeof row.value === 'string' && !numberPattern.test(row.value) && !row.enumDescription
                  ? `"${row.value}"`
                  : String(row.value);
          const usable = row.value !== undefined && actions(row, props).length > 0;
          return (
            <Box sx={{ display: 'flex', flexWrap: 'wrap', columnGap: 1.5, alignItems: 'baseline' }}>
              <Tooltip title={row.description} placement="left">
                <Typography variant="body2" component="span" sx={{ fontFamily: monoFont, fontWeight: 600 }}>
                  {row.name}
                </Typography>
              </Tooltip>
              <Tooltip title={row.enumDescription ?? ''}>
                <Typography
                  variant="body2"
                  component={usable ? 'button' : 'span'}
                  type={usable ? 'button' : undefined}
                  tabIndex={usable ? -1 : undefined}
                  aria-label={usable ? texts.valueActions(row.name) : undefined}
                  onClick={
                    usable
                      ? (e: React.MouseEvent<HTMLElement>) => {
                          e.stopPropagation();
                          open(row, e.currentTarget);
                        }
                      : undefined
                  }
                  sx={
                    usable
                      ? {
                          fontFamily: monoFont,
                          border: 0,
                          background: 'none',
                          p: 0,
                          cursor: 'pointer',
                          color: 'primary.main',
                          textAlign: 'left',
                          overflowWrap: 'anywhere',
                          '&:hover': { textDecoration: 'underline' },
                        }
                      : { fontFamily: monoFont, color: 'text.secondary', overflowWrap: 'anywhere' }
                  }
                >
                  {text}
                </Typography>
              </Tooltip>
              {row.unit && (
                <Typography variant="body2" component="span" color="text.secondary">
                  {row.unit}
                </Typography>
              )}
              {(row.count ?? 0) > childLimit && row.expanded && (
                <Typography variant="caption">{texts.moreItems(childLimit)}</Typography>
              )}
            </Box>
          );
        }}
      </Tree>
      <Menu open={menu !== null} anchorEl={menu?.anchor} onClose={() => setMenu(null)}>
        {menu &&
          actions(menu.row, props).map(([name, run]) => (
            <MenuItem
              key={name}
              onClick={() => {
                setMenu(null);
                run();
              }}
            >
              {name}
            </MenuItem>
          ))}
      </Menu>
    </>
  );
}
