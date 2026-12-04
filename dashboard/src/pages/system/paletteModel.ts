/** The value `PUT /palettes/active` takes to follow the terminal's own colors instead of a palette. */
export const SYSTEM_PALETTE = 'system';

/** Color roles in display order, with their catalog keys (PaletteDto.colors). */
export const PALETTE_ROLES: Array<[string, string]> = [
  ['background', 'palettes.roleBackground'],
  ['surface', 'palettes.roleSurface'],
  ['surfaceAlt', 'palettes.roleSurfaceAlt'],
  ['border', 'palettes.roleBorder'],
  ['text', 'palettes.roleText'],
  ['muted', 'palettes.roleMuted'],
  ['accent', 'palettes.roleAccent'],
  ['accentText', 'palettes.roleAccentText'],
  ['cursor', 'palettes.roleCursor'],
  ['selection', 'palettes.roleSelection'],
  ['success', 'palettes.roleSuccess'],
  ['warning', 'palettes.roleWarning'],
  ['error', 'palettes.roleError'],
  ['info', 'palettes.roleInfo'],
];

/** The roles a row preview shows as dots. */
export const PREVIEW_ROLES = ['accent', 'success', 'warning', 'error', 'info', 'muted'];
