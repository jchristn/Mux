/**
 * English source catalog, merged from one file per product area. Every other locale has the same keys (checked by
 * `npm test` and by the type system through `Translated`). Keys are stable identifiers; values use i18next
 * {{interpolation}} and plural suffixes (`_one`, `_other`, ...).
 */
import { chat } from './chat';
import { config } from './config';
import { core } from './core';
import { endpoints } from './endpoints';
import { home } from './home';
import { observe } from './observe';
import { system } from './system';
import { workspace } from './workspace';
import type { Strings, Translated } from './types';

export const en = { ...core, ...home, ...endpoints, ...chat, ...config, ...observe, ...system, ...workspace };

/** The shape of the English catalog. */
export type Catalog = Strings<typeof en>;

/** The shape every translated catalog must have. */
export type LocaleCatalog = Translated<Catalog>;

export type { PluralSuffix, Strings, Translated } from './types';
