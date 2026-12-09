import { useTranslations, type Lang, type UiKey } from '../i18n';
import fr from '../i18n/fr.json';

/** The subset of UI strings whose keys start with one of the prefixes, for an island's props. */
export function stringsFor(lang: Lang, ...prefixes: string[]): Record<string, string> {
  const t = useTranslations(lang);
  const keys = (Object.keys(fr) as UiKey[]).filter((k) => prefixes.some((p) => k.startsWith(p)));
  return Object.fromEntries(keys.map((k) => [k, t(k)]));
}
