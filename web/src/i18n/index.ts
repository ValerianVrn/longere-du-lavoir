import fr from './fr.json';
import en from './en.json';

export const locales = ['fr', 'en'] as const;
export type Lang = (typeof locales)[number];
export type UiKey = keyof typeof fr;

const dictionaries: Record<Lang, Record<UiKey, string>> = { fr, en };

/** Returns a translator for the given language. Unknown keys fail the type check; {name} placeholders are replaced. */
export function useTranslations(lang: Lang) {
  return (key: UiKey, params?: Record<string, string | number>): string => {
    let text = dictionaries[lang][key];
    if (params) {
      for (const [name, value] of Object.entries(params)) text = text.replaceAll(`{${name}}`, String(value));
    }
    return text;
  };
}

export function langFromUrl(url: URL): Lang {
  return url.pathname === '/en' || url.pathname.startsWith('/en/') ? 'en' : 'fr';
}

/** Picks the French or English variant of a bilingual content field: bi(lang, d.titre_fr, d.titre_en). */
export function bi<T>(lang: Lang, fr: T, en: T): T {
  return lang === 'fr' ? fr : en;
}
