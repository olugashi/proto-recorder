import { createTheme, type Theme } from '@mui/material/styles';
import type { PaletteMode } from '@mui/material';

const mono = '"Cascadia Code", "Consolas", "SFMono-Regular", "Menlo", monospace';

/** Syntax colors for the JSON / ICD views, per palette mode. */
interface SyntaxColors {
  key: string;
  string: string;
  number: string;
  bool: string;
  null: string;
  punct: string;
}

// Extend the MUI palette with our custom color groups so components can read them from the theme.
declare module '@mui/material/styles' {
  interface Palette {
    syntax: SyntaxColors;
    activityBar: string;
  }
  interface PaletteOptions {
    syntax?: SyntaxColors;
    activityBar?: string;
  }
}

const dark = {
  primary: '#90caf9',
  warning: '#ffa726',
  error: '#f44336',
  background: { default: '#121212', paper: '#1e1e1e' },
  syntax: { key: '#9cdcfe', string: '#ce9178', number: '#b5cea8', bool: '#569cd6', null: '#808080', punct: '#8a8a8a' },
  activityBar: '#333333',
  scrollThumb: '#424242',
  scrollThumbHover: '#4f4f4f',
};

const light = {
  // Darker than in proto-monitor, so that coloured text on the background has a contrast of 4.5:1.
  primary: '#1565c0',
  warning: '#a14a00',
  error: '#c62828',
  background: { default: '#f5f5f5', paper: '#ffffff' },
  syntax: { key: '#0451a5', string: '#a31515', number: '#098658', bool: '#0000ff', null: '#808080', punct: '#6a6a6a' },
  activityBar: '#e0e0e0',
  scrollThumb: '#c1c1c1',
  scrollThumbHover: '#a8a8a8',
};

/**
 * Build the Material theme for a given mode. A dark palette is the default,
 * but the app also offers a light ("day") mode; everything else is stock MUI. Density is dialled
 * down (small controls, compact spacing) because the UI packs a lot of rows into little space.
 */
export function makeTheme(mode: PaletteMode): Theme {
  const c = mode === 'dark' ? dark : light;
  return createTheme({
    palette: {
      mode,
      primary: { main: c.primary },
      secondary: { main: '#ce93d8' },
      success: { main: '#66bb6a' },
      warning: { main: c.warning },
      error: { main: c.error },
      background: c.background,
      syntax: c.syntax,
      activityBar: c.activityBar,
    },
    typography: {
      fontFamily: '"Roboto", "Segoe UI", system-ui, -apple-system, sans-serif',
      fontSize: 13,
    },
    shape: { borderRadius: 4 },
    components: {
      MuiTextField: { defaultProps: { size: 'small', variant: 'outlined' } },
      MuiSelect: { defaultProps: { size: 'small' } },
      MuiButton: { defaultProps: { size: 'small' } },
      MuiIconButton: { defaultProps: { size: 'small' } },
      MuiToggleButtonGroup: { defaultProps: { size: 'small' } },
      MuiTooltip: { defaultProps: { arrow: true } },
      // Scrollbars follow the palette mode (previously fixed dark values in global.css).
      MuiInputBase: { styleOverrides: { input: { '&::placeholder': { opacity: 0.75 } } } },
      // A text field shows its focus with its own border. A second outline crosses its label.
      MuiOutlinedInput: { styleOverrides: { input: { '&:focus-visible': { outline: 'none !important' } } } },
      MuiCssBaseline: {
        styleOverrides: {
          ':focus-visible, .Mui-focusVisible': { outline: `2px solid ${c.primary} !important`, outlineOffset: -2 },
          '::-webkit-scrollbar': { width: 10, height: 10 },
          '::-webkit-scrollbar-thumb': { background: c.scrollThumb, borderRadius: 5 },
          '::-webkit-scrollbar-thumb:hover': { background: c.scrollThumbHover },
          '::-webkit-scrollbar-track': { background: 'transparent' },
        },
      },
    },
  });
}

/** Shared monospace font stack for JSON / ICD / flow views. */
export const monoFont = mono;
