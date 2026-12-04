/** Plural suffixes i18next resolves through Intl.PluralRules (CLDR categories). */
export type PluralSuffix = '_zero' | '_one' | '_two' | '_few' | '_many' | '_other';

/** A catalog tree with every leaf widened to string. */
export type Strings<T> = { [K in keyof T]: T[K] extends string ? string : Strings<T[K]> };

/**
 * The shape a translated catalog must have: every key of the English tree except plural forms, which differ by
 * language (Japanese has only `_other`, Arabic has all six). `scripts/check-i18n.mjs` checks that each locale has
 * exactly the plural categories its language uses.
 */
export type Translated<T> = {
  [K in keyof T as K extends `${string}${PluralSuffix}` ? never : K]: T[K] extends string ? string : Translated<T[K]>;
} & { [key: `${string}${PluralSuffix}`]: string };
