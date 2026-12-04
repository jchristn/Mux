import type { LocaleCatalog } from '../../en';
import { chat } from './chat';
import { config } from './config';
import { core } from './core';
import { endpoints } from './endpoints';
import { home } from './home';
import { observe } from './observe';
import { system } from './system';
import { workspace } from './workspace';

/** it catalog, merged from its area files. */
export const it: LocaleCatalog = {
  ...core,
  ...home,
  ...endpoints,
  ...chat,
  ...config,
  ...observe,
  ...system,
  ...workspace,
};
