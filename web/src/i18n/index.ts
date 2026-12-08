import fr from './fr.json';
import en from './en.json';

export const locales = ['fr', 'en'] as const;
export type Lang = (typeof locales)[number];
export type UiKey = keyof typeof fr;

const dictionaries: Record<Lang, Record<UiKey, string>> = { fr, en };

/** Returns a translator for the given language. Missing keys fail the type check. */
export function useTranslations(lang: Lang) {
  return (key: UiKey): string => dictionaries[lang][key];
}

export function langFromUrl(url: URL): Lang {
  return url.pathname === '/en' || url.pathname.startsWith('/en/') ? 'en' : 'fr';
}
