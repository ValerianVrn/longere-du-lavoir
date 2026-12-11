import { useEffect, useRef, useState } from 'preact/hooks';
import { describeChanges, extraChecks, itemLabel, merge, validate, defaultValue, choiceLabel, titleAt, type Errors, type Json, type JsonObject, type Schema } from '../../lib/contentEditor';
import { Field, FieldErrors, Properties, fieldId, type FormContext } from './ContentForm';

/**
 * "Contenu" in /admin (backlog J3, ADR 0007): the merchant edits the site's content, sees a summary of the changes,
 * publishes (one commit through /api/gestion/contenu), then follows the deploy. French only.
 */

interface FileView {
  fichier: string;
  sha: string;
  contenu: Json;
}
interface Collection {
  id: string;
  titre: string;
  type: 'fichier' | 'dossier';
  resume: string[];
  tri: string | null;
  fixe: boolean;
  schema: Schema;
  fichiers: FileView[];
}
type Overview = { actif: false } | { actif: true; collections: Collection[] };
type View = { kind: 'home' } | { kind: 'list'; id: string } | { kind: 'edit'; id: string; fichier: string | null };
type Publication = { commit: string; etat: 'en_cours' | 'en_ligne' | 'echec' | 'inconnu'; depuis: string | null };
type Pending = { chemin: string; blob: string };

interface Props {
  /** Tells the admin whether leaving this tab would drop unsaved changes. */
  onDirty: (dirty: boolean) => void;
}

/** The three things a merchant changes most (dedicated entries), then everything else. */
const QUICK: { id: string; title: string; text: string }[] = [
  { id: 'horaires', title: 'Horaires et fermetures', text: 'Semaine, fermetures exceptionnelles, retrait des paniers' },
  { id: 'annonces', title: "Bandeau d'annonce", text: "Message en haut de l'accueil, entre deux dates" },
  { id: 'evenements', title: 'Soirées', text: 'Agenda : ajouter, modifier, supprimer' },
];

const LEAVE = 'Vos modifications ne sont pas publiées. Les abandonner ?';
const POLL_MS = 10_000;
const same = (a: unknown, b: unknown) => JSON.stringify(a) === JSON.stringify(b);
const clone = <T,>(x: T): T => JSON.parse(JSON.stringify(x)) as T;
const time = (iso: string) => new Intl.DateTimeFormat('fr-FR', { hour: '2-digit', minute: '2-digit', timeZone: 'Europe/Paris' }).format(new Date(iso));

function summary(c: Collection, f: FileView): { title: string; details: string[] } {
  const props = c.schema.properties ?? {};
  const v = (f.contenu ?? {}) as JsonObject;
  const [first, ...rest] = c.resume;
  const shown = (k: string) => {
    const x = v[k];
    const s = props[k] ?? {};
    if (typeof x === 'number') return s.title?.includes('€') ? `${x.toLocaleString('fr-FR', { minimumFractionDigits: Number.isInteger(x) ? 0 : 2 })} €` : `${x} ${s.title?.toLowerCase().includes('place') ? 'places' : ''}`.trim();
    if (typeof x === 'string' && /^\d{4}-\d{2}-\d{2}$/.test(x)) return new Intl.DateTimeFormat('fr-FR', { day: 'numeric', month: 'short', year: 'numeric', timeZone: 'UTC' }).format(new Date(`${x}T12:00:00Z`));
    if (s.enum) return choiceLabel(s, x as Json);
    return String(x ?? '');
  };
  return { title: first ? String(v[first] ?? f.fichier) : f.fichier, details: rest.map(shown).filter(Boolean) };
}

function sorted(c: Collection): FileView[] {
  const key = c.tri;
  return [...c.fichiers].sort((a, b) => {
    const [x, y] = [(a.contenu as JsonObject)?.[key ?? ''], (b.contenu as JsonObject)?.[key ?? '']];
    if (key && x !== y) return String(x).localeCompare(String(y), 'fr', { numeric: true });
    return a.fichier.localeCompare(b.fichier);
  });
}

/** Resizes a photo to 2000 px at most (canvas, JPEG 85 %), and makes a small data: preview (blob: URLs are outside the CSP). */
async function resize(file: File): Promise<{ jpeg: Blob; preview: string }> {
  const bitmap = await createImageBitmap(file, { imageOrientation: 'from-image' });
  const draw = (max: number) => {
    const scale = Math.min(1, max / Math.max(bitmap.width, bitmap.height));
    const canvas = document.createElement('canvas');
    canvas.width = Math.round(bitmap.width * scale);
    canvas.height = Math.round(bitmap.height * scale);
    canvas.getContext('2d')!.drawImage(bitmap, 0, 0, canvas.width, canvas.height);
    return canvas;
  };
  const big = draw(2000);
  const jpeg = await new Promise<Blob>((ok, ko) => big.toBlob((b) => (b ? ok(b) : ko(new Error('toBlob'))), 'image/jpeg', 0.85));
  const preview = draw(480).toDataURL('image/jpeg', 0.75);
  bitmap.close();
  return { jpeg, preview };
}

/** Week grid of the hours: per day, closed or lunch/dinner with their times and covers. */
function HoursEditor({ schema, value, onChange, ctx }: { schema: Schema; value: JsonObject; onChange: (v: Json) => void; ctx: FormContext }) {
  const daySchema = schema.properties!.jours!.items!;
  const serviceSchema = daySchema.properties!.services!.items!;
  const days = (value.jours ?? []) as JsonObject[];
  const setDay = (i: number, day: JsonObject) => onChange({ ...value, jours: days.map((d, j) => (j === i ? day : d)) });
  const template = (service: 'midi' | 'soir', other?: JsonObject): JsonObject => ({
    ...(defaultValue(serviceSchema) as JsonObject),
    service,
    ...(service === 'midi' ? { debut: '12:00', derniere_arrivee: '13:30', fin: '14:00' } : { debut: '19:00', derniere_arrivee: '21:00', fin: '22:00' }),
    pas_minutes: (other?.pas_minutes as number) ?? 30,
    capacite: (other?.capacite as number) ?? 24,
  });
  const fields = ['debut', 'derniere_arrivee', 'fin', 'capacite', 'pas_minutes'];

  return (
    <div class="flex flex-col gap-6">
      <section aria-labelledby="semaine" class="flex flex-col gap-3">
        <div class="flex flex-col gap-0.5">
          <h3 id="semaine" class="m-0 font-sans text-lg font-semibold">
            La semaine
          </h3>
          <p class="text-sm text-muted">Un jour sans service est un jour de fermeture.</p>
        </div>
        <ol class="m-0 flex list-none flex-col gap-3 p-0">
          {days.map((day, i) => {
            const services = (day.services ?? []) as JsonObject[];
            const name = itemLabel(daySchema, day, i);
            const has = (s: string) => services.some((x) => x.service === s);
            const toggle = (s: 'midi' | 'soir') => {
              const next = has(s) ? services.filter((x) => x.service !== s) : [...services, template(s, services[0])];
              next.sort((a, b) => String(a.service).localeCompare(String(b.service)));
              setDay(i, { ...day, services: next });
            };
            const closed = services.length === 0;
            return (
              <li key={i} class="flex flex-col gap-3 rounded-theme border border-line bg-surface p-4">
                <div class="flex flex-wrap items-center justify-between gap-2">
                  <h4 class="m-0 font-sans text-base font-bold first-letter:uppercase">{name}</h4>
                  <div role="group" aria-label={`Services du ${name}`} class="flex flex-wrap gap-2">
                    {(['midi', 'soir'] as const).map((s) => (
                      <button key={s} type="button" aria-pressed={has(s)} onClick={() => toggle(s)} class={`min-h-12 cursor-pointer rounded-full border-[1.5px] px-4 text-[15px] font-semibold ${has(s) ? 'border-ink bg-ink text-bg' : 'border-field-line bg-surface text-ink'}`}>
                        {s === 'midi' ? 'Midi' : 'Soir'}
                      </button>
                    ))}
                    <button type="button" aria-pressed={closed} onClick={() => setDay(i, { ...day, services: [] })} class={`min-h-12 cursor-pointer rounded-full border-[1.5px] px-4 text-[15px] font-semibold ${closed ? 'border-ink bg-ink text-bg' : 'border-field-line bg-surface text-ink'}`}>
                      Fermé
                    </button>
                  </div>
                </div>
                {services.map((service, j) => {
                  const path = `jours[${i}].services[${j}]`;
                  const set = (key: string) => (x: Json) => setDay(i, { ...day, services: services.map((y, k) => (k === j ? { ...y, [key]: x } : y)) });
                  return (
                    <fieldset key={String(service.service)} class="m-0 grid min-w-0 gap-4 border-0 border-t border-line p-0 pt-3 sm:grid-cols-2 lg:grid-cols-[repeat(4,minmax(0,1fr))_auto]">
                      <legend class="float-left mb-1 w-full p-0 text-[15px] font-semibold sm:col-span-2 lg:col-span-5">{service.service === 'midi' ? 'Midi' : 'Soir'}</legend>
                      {fields.map((key) => (
                        <Field key={key} schema={serviceSchema.properties![key]!} value={service[key]} path={`${path}.${key}`} onChange={set(key)} ctx={ctx} />
                      ))}
                      <div class="sm:col-span-2 lg:col-span-5">
                        <FieldErrors path={path} errors={ctx.errors} />
                      </div>
                    </fieldset>
                  );
                })}
              </li>
            );
          })}
        </ol>
      </section>
      <Field schema={schema.properties!.fermetures!} value={value.fermetures} path="fermetures" onChange={(x) => onChange({ ...value, fermetures: x })} ctx={ctx} />
      <Properties schema={schema} value={value} path="" onChange={onChange} ctx={ctx} skip={['jours', 'fermetures']} />
    </div>
  );
}

export default function AdminContent({ onDirty }: Props) {
  const [data, setData] = useState<Overview | null>(null);
  const [error, setError] = useState('');
  const [view, setView] = useState<View>({ kind: 'home' });
  const [thumbs, setThumbs] = useState<Record<string, string>>({});
  // The entry being edited: its value when opened, the draft, and the photos uploaded for it (committed with it).
  const [original, setOriginal] = useState<Json>(null);
  const [draft, setDraft] = useState<Json>(null);
  const [sha, setSha] = useState<string | null>(null);
  const [pending, setPending] = useState<Pending[]>([]);
  const [errors, setErrors] = useState<Errors>({});
  const [step, setStep] = useState<'edit' | 'summary'>('edit');
  const [busy, setBusy] = useState(false);
  const [uploading, setUploading] = useState<string | null>(null);
  const [message, setMessage] = useState<{ text: string; reload?: boolean } | null>(null);
  const [publication, setPublication] = useState<Publication | null>(null);
  const top = useRef<HTMLDivElement>(null);

  const dirty = view.kind === 'edit' && (!same(draft, original) || pending.length > 0);

  useEffect(() => onDirty(dirty), [dirty]);
  useEffect(() => {
    if (!dirty) return;
    const warn = (e: BeforeUnloadEvent) => {
      e.preventDefault();
    };
    window.addEventListener('beforeunload', warn);
    return () => window.removeEventListener('beforeunload', warn);
  }, [dirty]);

  async function load(): Promise<Overview | null> {
    setError('');
    try {
      const res = await fetch('/api/gestion/contenu', { cache: 'no-store' });
      if (res.status === 401 || res.status === 403 || res.redirected) {
        setError('Accès réservé au commerçant : reconnectez-vous.');
        return null;
      }
      if (!res.ok) throw new Error(String(res.status));
      const body = (await res.json()) as Overview;
      setData(body);
      return body;
    } catch {
      setError('Impossible de charger le contenu. Vérifiez la connexion et réessayez.');
      return null;
    }
  }

  useEffect(() => {
    void load();
    fetch('/admin/images.json', { cache: 'no-store' })
      .then((r) => (r.ok ? r.json() : {}))
      .then((m: Record<string, string>) => setThumbs((t) => ({ ...m, ...t })))
      .catch(() => {});
  }, []);

  // Follows the deploy of the last publication until it is online or failed (about 2 minutes).
  useEffect(() => {
    if (!publication || publication.etat !== 'en_cours') return;
    const started = Date.now();
    const timer = window.setInterval(async () => {
      if (Date.now() - started > 15 * 60_000) return window.clearInterval(timer);
      try {
        const res = await fetch(`/api/gestion/contenu/publication?commit=${encodeURIComponent(publication.commit)}`, { cache: 'no-store' });
        if (!res.ok) return;
        const body = (await res.json()) as Omit<Publication, 'commit'>;
        if (body.etat !== 'en_cours') setPublication({ ...publication, etat: body.etat, depuis: body.depuis });
      } catch {
        // Try again at the next tick.
      }
    }, POLL_MS);
    return () => window.clearInterval(timer);
  }, [publication]);

  const collections = data?.actif ? data.collections : [];
  const find = (id: string) => collections.find((c) => c.id === id);

  function go(next: View) {
    if (dirty && !window.confirm(LEAVE)) return;
    setMessage(null);
    setErrors({});
    setStep('edit');
    setPending([]);
    if (next.kind === 'edit') {
      const c = find(next.id)!;
      const file = next.fichier === null ? null : c.fichiers.find((f) => f.fichier === next.fichier);
      const value = file ? clone(file.contenu) : defaultValue(c.schema);
      setOriginal(clone(value));
      setDraft(value);
      setSha(file?.sha ?? null);
    }
    setView(next);
    top.current?.scrollIntoView({ block: 'start' });
  }

  function open(id: string) {
    const c = find(id);
    if (!c) return;
    go(c.type === 'fichier' ? { kind: 'edit', id, fichier: c.fichiers[0]?.fichier ?? null } : { kind: 'list', id });
  }

  async function upload(file: File, path: string): Promise<string | null> {
    setUploading(path);
    try {
      const { jpeg, preview } = await resize(file);
      const v = (draft ?? {}) as JsonObject;
      const name = String(v.titre_fr || v.nom || file.name.replace(/\.[^.]+$/, ''));
      const res = await fetch(`/api/gestion/contenu/images?nom=${encodeURIComponent(name)}`, { method: 'POST', headers: { 'Content-Type': 'image/jpeg' }, body: jpeg });
      if (!res.ok) return null;
      const { chemin, blob } = (await res.json()) as Pending;
      setPending((p) => [...p, { chemin, blob }]);
      setThumbs((t) => ({ ...t, [chemin]: preview }));
      return chemin;
    } catch {
      return null;
    } finally {
      setUploading(null);
    }
  }

  function check(c: Collection): boolean {
    const found = merge(validate(c.schema, draft), extraChecks(c.id, draft));
    setErrors(found);
    if (Object.keys(found).length === 0) return true;
    setMessage({ text: `${Object.keys(found).length > 1 ? `${Object.keys(found).length} champs à corriger` : 'Un champ à corriger'} avant de publier.` });
    window.setTimeout(() => {
      const first = Object.keys(found)[0]!;
      const el = document.getElementById(fieldId(first)) ?? document.getElementById(fieldId(first.replace(/(\.[^.[\]]+|\[\d+\])$/, '')));
      el?.scrollIntoView({ block: 'center' });
      (el?.matches('input, select, textarea') ? el : el?.querySelector<HTMLElement>('input, select, textarea, button'))?.focus();
    }, 0);
    return false;
  }

  async function publish(c: Collection) {
    if (view.kind !== 'edit') return;
    setBusy(true);
    setMessage(null);
    const used = pending.filter((p) => JSON.stringify(draft).includes(`"${p.chemin}"`));
    const target = view.fichier ?? 'nouveau';
    try {
      const res = await fetch(`/api/gestion/contenu/${c.id}/${target}`, {
        method: 'PUT',
        headers: { 'Content-Type': 'application/json' },
        body: JSON.stringify({ contenu: draft, sha, images: used }),
      });
      if (res.ok) {
        const saved = (await res.json()) as { fichier: string; sha: string; commit: string | null };
        // Keep the list current without reloading: the branch now holds the draft.
        setData((d) =>
          d && d.actif
            ? { ...d, collections: d.collections.map((x) => (x.id !== c.id ? x : { ...x, fichiers: [...x.fichiers.filter((f) => f.fichier !== saved.fichier), { fichier: saved.fichier, sha: saved.sha, contenu: clone(draft) }] })) }
            : d,
        );
        setOriginal(clone(draft));
        setPending([]);
        setSha(saved.sha);
        setView({ kind: 'edit', id: c.id, fichier: saved.fichier });
        setStep('edit');
        if (saved.commit) setPublication({ commit: saved.commit, etat: 'en_cours', depuis: null });
        else setMessage({ text: 'Aucun changement à publier.' });
      } else if (res.status === 400) {
        const body = (await res.json().catch(() => ({}))) as { errors?: Errors };
        setErrors(body.errors ?? {});
        setStep('edit');
        setMessage({ text: 'Le site a refusé certains champs : corrigez-les puis publiez à nouveau.' });
      } else if (res.status === 409) {
        const body = (await res.json().catch(() => ({}))) as { title?: string };
        setStep('edit');
        setMessage({ text: `${body.title ?? 'Modifié entre-temps'}.`, reload: body.title?.startsWith('Modifié') ?? true });
      } else if (res.status === 401 || res.status === 403 || res.redirected) {
        setMessage({ text: 'Accès réservé au commerçant : reconnectez-vous, puis publiez à nouveau.' });
      } else {
        setMessage({ text: "La publication n'a pas abouti : rien n'a changé sur le site. Réessayez dans un instant." });
      }
    } catch {
      setMessage({ text: 'Pas de connexion : rien n’a été publié. Réessayez dans un instant.' });
    }
    setBusy(false);
  }

  async function remove(c: Collection) {
    if (view.kind !== 'edit' || !view.fichier || !sha) return;
    const name = summary(c, { fichier: view.fichier, sha, contenu: original }).title;
    if (!window.confirm(`Supprimer « ${name} » du site ?`)) return;
    setBusy(true);
    const res = await fetch(`/api/gestion/contenu/${c.id}/${view.fichier}?sha=${sha}`, { method: 'DELETE' }).catch(() => null);
    setBusy(false);
    if (res?.ok) {
      const { commit } = (await res.json()) as { commit: string };
      const gone = view.fichier;
      setData((d) => (d && d.actif ? { ...d, collections: d.collections.map((x) => (x.id !== c.id ? x : { ...x, fichiers: x.fichiers.filter((f) => f.fichier !== gone) })) } : d));
      setOriginal(draft);
      setView({ kind: 'list', id: c.id });
      setPublication({ commit, etat: 'en_cours', depuis: null });
    } else if (res?.status === 409) {
      setMessage({ text: 'Modifié entre-temps, rechargez la page.', reload: true });
    } else {
      setMessage({ text: "La suppression n'a pas abouti : rien n'a changé sur le site." });
    }
  }

  /** After a conflict: fresh content from the branch; unsaved changes are dropped only once the merchant agrees. */
  async function reload() {
    if (dirty && !window.confirm('Recharger la page efface vos modifications non publiées. Continuer ?')) return;
    const current = view;
    const fresh = await load();
    if (!fresh?.actif) return;
    setOriginal(null);
    setDraft(null);
    setPending([]);
    setMessage(null);
    setErrors({});
    setStep('edit');
    if (current.kind === 'edit') {
      const c = fresh.collections.find((x) => x.id === current.id)!;
      const file = current.fichier ? c.fichiers.find((f) => f.fichier === current.fichier) : null;
      if (file) {
        setOriginal(clone(file.contenu));
        setDraft(clone(file.contenu));
        setSha(file.sha);
      } else setView({ kind: 'list', id: current.id });
    }
  }

  const clear = (path: string) => setErrors((all) => Object.fromEntries(Object.entries(all).filter(([k]) => k !== path)));
  const ctx = (): FormContext => ({ errors, thumbs, uploading, upload, clear });

  const banner = publication && (
    <div role="status" class={`flex items-start gap-3 rounded-theme border p-4 text-[15px] leading-[22px] ${publication.etat === 'echec' ? 'border-error' : 'border-line'} bg-surface`}>
      {publication.etat === 'en_cours' && <span aria-hidden="true" class="mt-1 size-3 shrink-0 animate-pulse rounded-full bg-accent" />}
      <span class="font-semibold">
        {publication.etat === 'en_cours'
          ? 'Publication en cours (environ 2 min)'
          : publication.etat === 'en_ligne'
            ? `En ligne depuis ${publication.depuis ? time(publication.depuis) : 'un instant'}`
            : publication.etat === 'echec'
              ? "La publication a échoué : rien n'a changé sur le site. Appelez Valérian."
              : 'Publication enregistrée.'}
      </span>
    </div>
  );

  if (error) {
    return (
      <p role="alert" class="rounded-theme border border-line bg-surface p-3 text-sm">
        {error}
      </p>
    );
  }
  if (!data) return <p class="text-sm text-muted">Chargement…</p>;
  if (!data.actif) {
    return (
      <div class="flex flex-col gap-2 rounded-theme border border-line bg-surface p-4 text-[15px] leading-[22px]">
        <h2 class="m-0 font-sans text-lg font-semibold">La modification du site n'est pas encore activée</h2>
        <p>Pour l'instant, Valérian fait les changements pour vous : appelez-le ou envoyez-lui un e-mail avec ce qu'il faut modifier (horaires, carte, photos…).</p>
      </div>
    );
  }

  const back = (label: string, next: View) => (
    <button type="button" onClick={() => go(next)} class="inline-flex min-h-12 cursor-pointer items-center gap-1.5 self-start text-[15px] font-semibold text-accent">
      <span aria-hidden="true">←</span> {label}
    </button>
  );

  if (view.kind === 'home') {
    const others = collections.filter((c) => !QUICK.some((q) => q.id === c.id));
    const tile = (id: string, title: string, text?: string) => (
      <li key={id}>
        <button type="button" onClick={() => open(id)} class="flex min-h-14 w-full cursor-pointer flex-col items-start justify-center gap-0.5 rounded-theme border border-line bg-surface px-4 py-3 text-left">
          <span class="text-base font-semibold">{title}</span>
          {text && <span class="text-sm leading-5 text-muted">{text}</span>}
        </button>
      </li>
    );
    return (
      <div ref={top} class="flex flex-col gap-5">
        {banner}
        <p class="text-[15px] leading-[22px] text-muted">Modifiez votre site ici. Chaque publication est en ligne en 2 minutes environ.</p>
        <ul class="m-0 grid list-none gap-3 p-0 lg:grid-cols-3">{QUICK.filter((q) => find(q.id)).map((q) => tile(q.id, q.title, q.text))}</ul>
        <h2 class="m-0 font-sans text-lg font-semibold">Tout le contenu</h2>
        <ul class="m-0 grid list-none gap-3 p-0 lg:grid-cols-2">{others.map((c) => tile(c.id, c.titre))}</ul>
      </div>
    );
  }

  const c = find(view.id)!;

  if (view.kind === 'list') {
    const files = sorted(c);
    const noun = c.id === 'annonces' ? 'une annonce' : c.id === 'evenements' ? 'une soirée' : 'une fiche';
    return (
      <div ref={top} class="flex flex-col gap-4">
        {back('Contenu', { kind: 'home' })}
        {banner}
        <div class="flex flex-wrap items-center justify-between gap-3">
          <h2 class="m-0 text-2xl leading-8">{c.titre}</h2>
          {!c.fixe && (
            <button type="button" class="btn-primary w-auto min-w-48" onClick={() => go({ kind: 'edit', id: c.id, fichier: null })}>
              Ajouter {noun}
            </button>
          )}
        </div>
        {files.length === 0 && <p class="text-[15px] text-muted">Rien pour le moment.</p>}
        <ul class="m-0 flex list-none flex-col gap-2 p-0">
          {files.map((f) => {
            const s = summary(c, f);
            return (
              <li key={f.fichier}>
                <button type="button" onClick={() => go({ kind: 'edit', id: c.id, fichier: f.fichier })} class="flex min-h-14 w-full cursor-pointer items-center justify-between gap-3 rounded-theme border border-line bg-surface px-4 py-3 text-left">
                  <span class="flex min-w-0 flex-col">
                    <span class="font-semibold">{s.title}</span>
                    {s.details.length > 0 && <span class="text-sm text-muted">{s.details.join(' · ')}</span>}
                  </span>
                  <span aria-hidden="true" class="text-muted">›</span>
                </button>
              </li>
            );
          })}
        </ul>
      </div>
    );
  }

  // Editing one entry.
  const isNew = view.fichier === null;
  const changes = step === 'summary' ? describeChanges(c.schema, original, draft) : [];
  const title = isNew ? (c.id === 'annonces' ? 'Nouvelle annonce' : c.id === 'evenements' ? 'Nouvelle soirée' : 'Nouvelle fiche') : c.type === 'fichier' ? c.titre : summary(c, { fichier: view.fichier!, sha: sha ?? '', contenu: original }).title;
  const errorList = Object.keys(errors);

  return (
    <div ref={top} class="flex flex-col gap-5">
      {back(c.type === 'fichier' ? 'Contenu' : c.titre, c.type === 'fichier' ? { kind: 'home' } : { kind: 'list', id: c.id })}
      {banner}
      <h2 class="m-0 text-2xl leading-8">{title}</h2>

      {message && (
        <div role="alert" class="flex flex-col gap-3 rounded-theme border border-error bg-surface p-4 text-[15px] leading-[22px] sm:flex-row sm:items-center sm:justify-between">
          <span class="font-semibold">{message.text}</span>
          {message.reload && (
            <button type="button" class="btn-outline shrink-0" onClick={reload}>
              Recharger
            </button>
          )}
        </div>
      )}
      {errorList.length > 0 && step === 'edit' && (
        <ul class="m-0 flex list-none flex-col gap-1 p-0 text-sm text-error">
          {errorList.slice(0, 6).map((p) => (
            <li key={p}>
              <a href={`#${fieldId(p)}`} class="font-semibold underline">
                {titleAt(c.schema, p)}
              </a>{' '}
              : {errors[p]!.join(' ')}
            </li>
          ))}
        </ul>
      )}

      {step === 'summary' ? (
        <section aria-labelledby="resume" class="flex flex-col gap-4 rounded-theme border-2 border-accent bg-surface p-4">
          <h3 id="resume" class="m-0 font-sans text-lg font-semibold">
            {isNew ? 'Ajouter au site' : changes.length ? 'Vos changements' : 'Aucun changement'}
          </h3>
          {isNew ? (
            <p class="text-[15px]">« {String((draft as JsonObject)[c.resume[0] ?? ''] ?? '')} » sera ajouté au site.</p>
          ) : (
            <ul class="m-0 flex list-disc flex-col gap-1.5 pl-5 text-[15px] leading-[22px]">
              {changes.map((line) => (
                <li key={line}>{line}</li>
              ))}
            </ul>
          )}
          <div class="grid grid-cols-2 gap-2 lg:flex">
            <button type="button" class="btn-primary lg:w-auto lg:px-6" disabled={busy || (!isNew && changes.length === 0 && pending.length === 0)} onClick={() => publish(c)}>
              {busy ? 'Publication…' : 'Publier'}
            </button>
            <button type="button" class="btn-outline" disabled={busy} onClick={() => setStep('edit')}>
              Annuler
            </button>
          </div>
        </section>
      ) : (
        <form
          class="flex flex-col gap-5"
          noValidate
          onSubmit={(e) => {
            e.preventDefault();
            if (check(c)) setStep('summary');
          }}
        >
          {c.id === 'horaires' ? (
            <HoursEditor schema={c.schema} value={(draft ?? {}) as JsonObject} onChange={setDraft} ctx={ctx()} />
          ) : (
            <Properties schema={c.schema} value={draft} path="" onChange={setDraft} ctx={ctx()} />
          )}
          <FieldErrors path="contenu" errors={errors} />
          <div class="sticky bottom-0 -mx-5 flex flex-col gap-2 border-t border-line bg-bg px-5 py-3 lg:static lg:mx-0 lg:flex-row lg:border-0 lg:bg-transparent lg:px-0">
            <button type="submit" class="btn-primary lg:w-auto lg:px-6" disabled={busy || !!uploading || (!dirty && !isNew)}>
              Publier
            </button>
            {!isNew && c.type === 'dossier' && !c.fixe && (
              <button type="button" class="btn-outline text-error lg:ml-auto" disabled={busy} onClick={() => remove(c)}>
                Supprimer
              </button>
            )}
          </div>
        </form>
      )}
    </div>
  );
}

