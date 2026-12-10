/**
 * Logic of the content editor in /admin (backlog J3, ADR 0007), without UI: reading the JSON Schemas the build writes
 * from the Zod schemas (scripts/content-schemas.ts), checking a value in the browser with the same rules and French
 * messages as the API (api/Services/ContentEditing/JsonSchemaValidator.cs), building new entries, and describing
 * the changes in plain words before publishing. The API stays the authority.
 */

export type Json = null | boolean | number | string | Json[] | { [key: string]: Json };
export type JsonObject = { [key: string]: Json };

export interface Schema {
  type?: 'object' | 'array' | 'string' | 'number' | 'integer' | 'boolean';
  title?: string;
  description?: string;
  properties?: Record<string, Schema>;
  required?: string[];
  additionalProperties?: boolean;
  items?: Schema;
  minItems?: number;
  maxItems?: number;
  enum?: (string | number)[];
  const?: Json;
  anyOf?: Schema[];
  minimum?: number;
  maximum?: number;
  exclusiveMinimum?: number;
  exclusiveMaximum?: number;
  multipleOf?: number;
  minLength?: number;
  maxLength?: number;
  pattern?: string;
  format?: string;
  default?: Json;
  libelles?: string[];
  multiligne?: boolean;
}

export type Errors = Record<string, string[]>;

export const TIME = '^([01]\\d|2[0-3]):[0-5]\\d$';
export const DATE = '^\\d{4}-\\d{2}-\\d{2}$';

/** A union of "" and a real field (optional link): the editor shows the real field, which may stay empty. */
export function main(s: Schema): Schema {
  if (!s.anyOf) return s;
  const option: Schema = { ...(s.anyOf.find((o) => o.const === undefined) ?? s.anyOf[0]!) };
  if (s.title !== undefined) option.title = s.title;
  if (s.description !== undefined) option.description = s.description;
  if (s.multiligne !== undefined) option.multiligne = s.multiligne;
  return option;
}

export function isPhoto(s: Schema): boolean {
  const p = s.properties;
  return s.type === 'object' && !!p && 'image' in p && 'alt_fr' in p && 'alt_en' in p;
}

/** The unit in a label: "Prix (€)" → "€", "Acompte à la réservation (%)" → "%". */
export function unit(title = ''): string | null {
  const m = /\((€|%|min|h)\)\s*$/.exec(title);
  return m ? m[1]! : null;
}

export function withoutUnit(title = ''): string {
  return unit(title) ? title.replace(/\s*\((€|%|min|h)\)\s*$/, '') : title;
}

export const join = (path: string, key: string | number) =>
  typeof key === 'number' ? `${path}[${key}]` : path ? `${path}.${key}` : key;

/** The label of a closed list's value ("mardi" → "Mardi"). */
export function choiceLabel(s: Schema, value: Json): string {
  const i = s.enum?.indexOf(value as string | number) ?? -1;
  return i >= 0 && s.libelles?.[i] ? s.libelles[i]! : String(value);
}

/** A new value for a schema: empty texts, no photo, false, the first choice, the minimum number (100 for "ordre"). */
export function defaultValue(s: Schema, key = ''): Json {
  s = main(s);
  if (s.default !== undefined) return s.default;
  if (s.enum) return s.type === 'array' ? [] : s.enum[0]!;
  switch (s.type) {
    case 'object':
      return Object.fromEntries(Object.entries(s.properties ?? {}).map(([k, child]) => [k, defaultValue(child, k)]));
    case 'array':
      return Array.from({ length: s.minItems ?? 0 }, () => defaultValue(s.items ?? {}));
    case 'number':
    case 'integer':
      if (key === 'ordre') return 100;
      return s.minimum ?? (s.exclusiveMinimum !== undefined ? s.exclusiveMinimum + (s.type === 'integer' ? 1 : 0.01) : 0);
    case 'boolean':
      return false;
    default:
      return '';
  }
}

const plural = (n: number, word: string) => (n === 1 ? `1 ${word}` : `${n} ${word}s`);
const fr = (n: number) => n.toLocaleString('fr-FR');

function formatError(format: string | undefined, text: string): string | null {
  switch (format) {
    case 'date': {
      const d = new Date(`${text}T12:00:00Z`);
      return /^\d{4}-\d{2}-\d{2}$/.test(text) && !Number.isNaN(d.getTime()) && d.toISOString().startsWith(text) ? null : 'Date invalide.';
    }
    case 'uri':
      try {
        const u = new URL(text);
        return (u.protocol === 'https:' || u.protocol === 'http:') && u.hostname ? null : 'Adresse web invalide.';
      } catch {
        return 'Adresse web invalide.';
      }
    case 'email':
      return /^[^\s@]+@[^\s@]+\.[^\s@]+$/.test(text) ? null : 'Adresse e-mail invalide.';
    default:
      return null;
  }
}

/** Same rules and messages as the API's validator; keys are field paths ("jours[1].services[0].debut", root "contenu"). */
export function validate(schema: Schema, value: Json | undefined): Errors {
  const errors: Errors = {};
  const add = (path: string, message: string) => (errors[path || 'contenu'] ??= []).push(message);
  check(schema, value, '', add);
  return errors;
}

function check(s: Schema, v: Json | undefined, path: string, add: (path: string, message: string) => void): void {
  if (s.anyOf) {
    let reported: { errors: [string, string][]; constant: boolean } | null = null;
    for (const option of s.anyOf) {
      const errors: [string, string][] = [];
      check(option, v, path, (p, m) => errors.push([p, m]));
      if (errors.length === 0) return;
      const constant = option.const !== undefined;
      if (!reported || (!constant && reported.constant)) reported = { errors, constant };
    }
    reported!.errors.forEach(([p, m]) => add(p, m));
    return;
  }
  if (v === null || v === undefined) {
    add(path, 'Champ obligatoire.');
    return;
  }
  if (s.const !== undefined && JSON.stringify(v) !== JSON.stringify(s.const)) {
    add(path, 'Valeur non autorisée.');
    return;
  }
  if (s.enum && !s.enum.includes(v as string | number)) {
    add(path, 'Valeur non autorisée.');
    return;
  }
  switch (s.type) {
    case 'object': {
      if (typeof v !== 'object' || Array.isArray(v)) return add(path, 'Objet attendu.');
      for (const key of s.required ?? []) if (v[key] === undefined || v[key] === null) add(join(path, key), 'Champ obligatoire.');
      for (const [key, child] of Object.entries(v)) {
        const childSchema = s.properties?.[key];
        if (childSchema) {
          if (child !== null || !(s.required ?? []).includes(key)) check(childSchema, child, join(path, key), add);
        } else if (s.additionalProperties === false) add(join(path, key), 'Champ inconnu.');
      }
      return;
    }
    case 'array': {
      if (!Array.isArray(v)) return add(path, 'Liste attendue.');
      if (s.minItems !== undefined && v.length < s.minItems) add(path, `Au moins ${plural(s.minItems, 'élément')}.`);
      if (s.maxItems !== undefined && v.length > s.maxItems) add(path, `${plural(s.maxItems, 'élément')} au plus.`);
      if (s.items) v.forEach((item, i) => check(s.items!, item, join(path, i), add));
      return;
    }
    case 'string': {
      if (typeof v !== 'string') return add(path, 'Texte attendu.');
      const length = [...v].length;
      if (s.minLength !== undefined && length < s.minLength) {
        return add(path, length === 0 ? 'Champ obligatoire.' : `Au moins ${plural(s.minLength, 'caractère')}.`);
      }
      if (s.maxLength !== undefined && length > s.maxLength) add(path, `${plural(s.maxLength, 'caractère')} au plus.`);
      const formatMessage = s.format ? formatError(s.format, v) : null;
      if (formatMessage) add(path, formatMessage);
      else if (s.pattern && !new RegExp(s.pattern).test(v)) add(path, v === '' ? 'Champ obligatoire.' : 'Format invalide.');
      return;
    }
    case 'number':
    case 'integer': {
      if (typeof v !== 'number' || !Number.isFinite(v)) return add(path, 'Nombre attendu.');
      if (s.type === 'integer' && !Number.isInteger(v)) return add(path, 'Nombre entier attendu.');
      if (s.minimum !== undefined && v < s.minimum) add(path, `Au moins ${fr(s.minimum)}.`);
      if (s.exclusiveMinimum !== undefined && v <= s.exclusiveMinimum) add(path, `Plus de ${fr(s.exclusiveMinimum)}.`);
      if (s.maximum !== undefined && v > s.maximum) add(path, `${fr(s.maximum)} au plus.`);
      if (s.exclusiveMaximum !== undefined && v >= s.exclusiveMaximum) add(path, `Moins de ${fr(s.exclusiveMaximum)}.`);
      if (s.multipleOf) {
        // Decimal check on the text, as the API does: 12.5 is a multiple of 0.01, 12.505 is not.
        const decimals = (x: number) => (String(x).split('.')[1] ?? '').length;
        const scale = 10 ** Math.max(decimals(v), decimals(s.multipleOf));
        if (Math.round(v * scale) % Math.round(s.multipleOf * scale) !== 0) {
          add(path, s.multipleOf === 0.01 ? 'Deux décimales au plus.' : `Multiple de ${fr(s.multipleOf)} attendu.`);
        }
      }
      return;
    }
    case 'boolean':
      if (typeof v !== 'boolean') add(path, 'Oui ou non attendu.');
      return;
  }
}

/** Rules the JSON Schema can't hold (Zod `refine`), checked here too so the build doesn't fail on them. */
export function extraChecks(collection: string, v: Json): Errors {
  const errors: Errors = {};
  const add = (path: string, message: string) => (errors[path] ??= []).push(message);
  const o = (v ?? {}) as JsonObject;
  if ((collection === 'annonces' || collection === 'menus_fetes') && typeof o.debut === 'string' && typeof o.fin === 'string' && o.fin < o.debut) {
    add('fin', 'La date de fin doit suivre la date de début.');
  }
  const optionalImage = (key: string) => {
    const img = o[key] as JsonObject | undefined;
    if (img && img.image && (!String(img.alt_fr ?? '').trim() || !String(img.alt_en ?? '').trim())) {
      add(`${key}.alt_fr`, "Décrivez l'image en français et en anglais.");
    }
  };
  if (collection === 'carte') optionalImage('photo');
  if (collection === 'evenements') optionalImage('image');
  if (collection === 'paniers' && Array.isArray(o.options) && o.options.length > 0) {
    if (!String(o.options_titre_fr ?? '').trim()) add('options_titre_fr', 'Obligatoire quand il y a des options.');
    if (!String(o.options_titre_en ?? '').trim()) add('options_titre_en', 'Obligatoire quand il y a des options.');
  }
  if (collection === 'horaires') {
    const days = (o.jours ?? []) as JsonObject[];
    days.forEach((d, i) =>
      ((d.services ?? []) as JsonObject[]).forEach((s, j) => {
        const [debut, last, fin] = [String(s.debut), String(s.derniere_arrivee), String(s.fin)];
        if (!(debut <= last && last < fin)) add(`jours[${i}].services[${j}].derniere_arrivee`, 'Ouverture ≤ dernière réservation < fermeture.');
      }),
    );
    const r = (o.retrait ?? {}) as JsonObject;
    if (typeof r.debut === 'string' && typeof r.fin === 'string' && !(r.debut < r.fin)) add('retrait.fin', 'La fin des retraits suit le premier retrait.');
  }
  return errors;
}

export const merge = (a: Errors, b: Errors): Errors => {
  const out: Errors = { ...a };
  for (const [k, v] of Object.entries(b)) out[k] = [...(out[k] ?? []), ...v];
  return out;
};

/** How an array item is named in the summary: its day, service, title, name, date… or its number. */
export function itemLabel(s: Schema, item: Json, index: number): string {
  if (item && typeof item === 'object' && !Array.isArray(item)) {
    const props = s.properties ?? {};
    for (const key of ['jour', 'service', 'titre_fr', 'nom_fr', 'nom', 'auteur', 'titre', 'date', 'motif_fr']) {
      const v = item[key];
      if (typeof v === 'string' && v) return props[key]?.enum ? choiceLabel(props[key]!, v).toLowerCase() : frDate(v);
    }
    if (isPhoto(s) && typeof item.alt_fr === 'string' && item.alt_fr) return item.alt_fr;
  }
  if (typeof item === 'string' && item) return s.enum ? choiceLabel(s, item) : item;
  return `n° ${index + 1}`;
}

const MONTHS = ['janvier', 'février', 'mars', 'avril', 'mai', 'juin', 'juillet', 'août', 'septembre', 'octobre', 'novembre', 'décembre'];

/** "2027-01-04" → "4 janvier 2027"; anything else unchanged. */
export function frDate(text: string): string {
  const m = /^(\d{4})-(\d{2})-(\d{2})$/.exec(text);
  const month = m ? MONTHS[Number(m[2]) - 1] : undefined;
  return m && month ? `${Number(m[3])} ${month} ${m[1]}` : text;
}

function show(s: Schema, v: Json | undefined): string {
  s = main(s);
  if (v === undefined || v === null || v === '') return '(vide)';
  if (typeof v === 'boolean') return v ? 'oui' : 'non';
  if (s.enum) return choiceLabel(s, v);
  if (typeof v === 'number') {
    const u = unit(s.title);
    return u ? `${fr(v)} ${u}` : fr(v);
  }
  if (Array.isArray(v)) return v.length ? v.map((x) => show(s.items ?? {}, x)).join(', ') : '(aucun)';
  if (typeof v === 'object') return '…';
  const text = frDate(String(v));
  return text.length > 60 ? `« ${text.slice(0, 57)}… »` : s.multiligne ? `« ${text} »` : text;
}

const same = (a: Json | undefined, b: Json | undefined) => JSON.stringify(a) === JSON.stringify(b);

/**
 * The changes from `before` to `after`, one line each, in plain words:
 * "Mardi · soir · Ouverture : 19:00 → 19:30", "Photo changée", "Plats · ajouté : Bûche".
 */
export function describeChanges(schema: Schema, before: Json | undefined, after: Json | undefined, prefix: string[] = []): string[] {
  const s = main(schema);
  const label = (extra?: string) => [...prefix, ...(extra ? [extra] : [])].join(' · ');
  if (same(before, after)) return [];
  if (isPhoto(s)) {
    const b = (before ?? {}) as JsonObject;
    const a = (after ?? {}) as JsonObject;
    const lines: string[] = [];
    const name = prefix.length ? label() : 'Photo';
    if (b.image !== a.image) lines.push(!a.image ? `${name} : photo retirée` : !b.image ? `${name} : photo ajoutée` : `${name} : photo changée`);
    for (const key of ['alt_fr', 'alt_en']) {
      if (b[key] !== a[key]) lines.push(`${label(s.properties![key]!.title)} : ${show(s.properties![key]!, b[key])} → ${show(s.properties![key]!, a[key])}`);
    }
    return lines;
  }
  if (s.type === 'object' && s.properties) {
    const b = (before ?? {}) as JsonObject;
    const a = (after ?? {}) as JsonObject;
    return Object.entries(s.properties).flatMap(([key, child]) => describeChanges(child, b[key], a[key], [...prefix, child.title ?? key]));
  }
  if (s.type === 'array' && s.items && (main(s.items).type === 'object')) {
    const items = s.items;
    const b = (Array.isArray(before) ? before : []) as Json[];
    const a = (Array.isArray(after) ? after : []) as Json[];
    if (b.length === a.length) {
      if (b.every((x) => a.some((y) => same(x, y))) && a.every((y) => b.some((x) => same(x, y)))) return [`${label()} : ordre changé`];
      // Same number of items: compare them one by one, each named by its own label. Days and services name
      // themselves ("Mardi · soir · Ouverture"), so the list's own title is left out.
      const named = !!(main(items).properties?.jour || main(items).properties?.service);
      const base = named ? prefix.slice(0, -1) : prefix;
      return a.flatMap((item, i) => {
        const name = itemLabel(items, item, i);
        return describeChanges(items, b[i], item, [...base, base.length ? name : capitalize(name)]);
      });
    }
    const removed = b.filter((x) => !a.some((y) => same(x, y)));
    const added = a.filter((y) => !b.some((x) => same(x, y)));
    return [
      ...removed.map((x) => `${label()} · retiré : ${itemLabel(items, x, b.indexOf(x))}`),
      ...added.map((y) => `${label()} · ajouté : ${itemLabel(items, y, a.indexOf(y))}`),
    ];
  }
  return [`${[...prefix.slice(0, -1), withoutUnit(prefix[prefix.length - 1])].join(' · ')} : ${show(s, before)} → ${show(s, after)}`];
}

const capitalize = (t: string) => (t ? t[0]!.toUpperCase() + t.slice(1) : t);

/** Paths of every photo field and of each field (for an error shown at its field), used by the editor's error list. */
export function titleAt(schema: Schema, path: string): string {
  const parts = path.match(/[^.[\]]+/g) ?? [];
  let s: Schema | undefined = schema;
  const names: string[] = [];
  for (const part of parts) {
    s = s && main(s);
    if (!s) break;
    if (/^\d+$/.test(part)) {
      names.push(`n° ${Number(part) + 1}`);
      s = s.items;
    } else {
      s = s.properties?.[part];
      if (s?.title) names.push(s.title);
    }
  }
  return names.join(' · ') || 'Contenu';
}
