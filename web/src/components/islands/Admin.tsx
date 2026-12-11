import { useEffect, useRef, useState } from 'preact/hooks';
import { addDays, formatDay, parisDateTime, parisToday } from '../../lib/paris';
import { euros, hour } from '../../lib/format';
import AdminRooms from './AdminRooms';
import AdminContent from './AdminContent';

/** Merchant page, French only (backlog H, design/v2 AdminBureau and AdminMobile). */

type Kind = 'table' | 'chambre' | 'panier' | 'evenement' | 'devis';
type Item = {
  id: string;
  type: Kind;
  statut: string;
  heure: string;
  debut: string;
  quantite: number;
  detail: string;
  nom: string;
  telephone: string;
  email: string;
  demandesParticulieres: string[];
  note: string | null;
  montantCentimes: number;
  creeLe: string;
};
type Tiles = { date: string; couvertsMidi: number; couvertsSoir: number; arriveesChambres: number; paniersDate: string; paniersAPreparer: number };
type Overview = { periode: Period; du: string; au: string; tuiles: Tiles; demandes: Item[] };
type Period = 'jour' | 'demain' | '7j' | '30j';
type Tab = 'todo' | 'all' | Kind | 'contenu';
type Ask = { id: string; action: 'confirmee' | 'refusee' };

interface Props {
  demo: boolean;
  /** Show room blocks and iCal links in the Chambres tab. */
  rooms: boolean;
}

/**
 * One fixed tint per type, the same in every theme (I5): light background, dark text (contrast checked ≥ 4.5:1),
 * plus an icon so the type never relies on colour alone. `dot` is the tab buttons' colour mark.
 */
const KIND: Record<Kind, { label: string; tint: string; dot: string; icon: string }> = {
  table: {
    label: 'Table',
    tint: 'bg-[#DBEAFE] text-[#1E3A8A]',
    dot: 'bg-[#2563EB]',
    icon: 'M7 3v8M5 3v4a2 2 0 0 0 4 0V3M7 11v10M17 21V3c-2 1-3 4-3 7h3',
  },
  chambre: {
    label: 'Chambre',
    tint: 'bg-[#EDE9FE] text-[#4C1D95]',
    dot: 'bg-[#7C3AED]',
    icon: 'M3 5v14M3 15h18v4M21 15v-3a3 3 0 0 0-3-3h-8v6M6.5 12h1',
  },
  panier: {
    label: 'Panier',
    tint: 'bg-[#DCFCE7] text-[#14532D]',
    dot: 'bg-[#16A34A]',
    icon: 'M5 9h14l-1.5 10.5a1 1 0 0 1-1 .5h-9a1 1 0 0 1-1-.5zM9 9l3-5 3 5',
  },
  evenement: {
    label: 'Soirée',
    tint: 'bg-[#FEF3C7] text-[#78350F]',
    dot: 'bg-[#D97706]',
    icon: 'M9 18V5l12-2v13M9 18a3 3 0 1 1-6 0 3 3 0 0 1 6 0zM21 16a3 3 0 1 1-6 0 3 3 0 0 1 6 0z',
  },
  devis: {
    label: 'Devis',
    tint: 'bg-[#FFE4E6] text-[#881337]',
    dot: 'bg-[#E11D48]',
    icon: 'M14 3H6a1 1 0 0 0-1 1v16a1 1 0 0 0 1 1h12a1 1 0 0 0 1-1V8zM14 3v5h5M9 13h6M9 17h6',
  },
};

function KindLabel({ kind }: { kind: Kind }) {
  const k = KIND[kind];
  return (
    <span class={`inline-flex items-center gap-1 rounded-full px-2.5 py-1 text-[13px] font-semibold whitespace-nowrap ${k.tint}`}>
      <svg width="14" height="14" viewBox="0 0 24 24" fill="none" stroke="currentColor" stroke-width="2" stroke-linecap="round" stroke-linejoin="round" aria-hidden="true">
        <path d={k.icon} />
      </svg>
      {k.label}
    </span>
  );
}
const TABS: { k: Tab; label: string }[] = [
  { k: 'todo', label: 'À traiter' },
  { k: 'all', label: 'Tout' },
  { k: 'table', label: 'Tables' },
  { k: 'chambre', label: 'Chambres' },
  { k: 'panier', label: 'Paniers' },
  { k: 'evenement', label: 'Soirées' },
  { k: 'devis', label: 'Devis' },
  // Content editing (backlog J3, ADR 0007): next to the request tabs on desktop, in the tab grid on mobile.
  { k: 'contenu', label: 'Contenu' },
];
const PERIODS: { k: Period; label: string }[] = [
  { k: 'jour', label: "Aujourd'hui" },
  { k: 'demain', label: 'Demain' },
  { k: '7j', label: '7 jours' },
  { k: '30j', label: '30 jours' },
];
const TAG: Record<string, string> = { 'chaise-haute': 'chaise haute', poussette: 'poussette', 'fauteuil-roulant': 'fauteuil roulant' };
const WIDE = '(min-width: 1024px)';

const isTodo = (i: Item) => i.statut === 'demandee' || i.statut === 'nouvelle';
const local = (iso: string) => parisDateTime(new Date(iso));
const longDay = (d: string) => formatDay(d, 'fr', { weekday: 'long', day: 'numeric', month: 'long' });
const shortDay = (d: string) => formatDay(d, 'fr', { weekday: 'short', day: 'numeric' });
const telHref = (phone: string) => `tel:${phone.replace(/[^\d+]/g, '')}`;

function periodText(o: Overview): string {
  if (o.du === o.au) return longDay(o.du);
  const [from, to] = [new Date(`${o.du}T12:00:00Z`), new Date(`${o.au}T12:00:00Z`)];
  const sameMonth = from.getUTCMonth() === to.getUTCMonth();
  const start = formatDay(o.du, 'fr', sameMonth ? { day: 'numeric' } : { day: 'numeric', month: 'long' });
  return `Du ${start} au ${formatDay(o.au, 'fr', { day: 'numeric', month: 'long' })}`;
}

/** "Reçue aujourd'hui à 09:12", "Reçue hier", "Reçue le 3 déc." */
function received(i: Item, today: string): string {
  const { date, time } = local(i.creeLe);
  if (date === today) return `Reçue à ${hour(time)}`;
  if (date === addDays(today, -1)) return 'Reçue hier';
  return `Reçue le ${formatDay(date, 'fr', { day: 'numeric', month: 'short' })}`;
}

function detail(i: Item): string {
  if (i.type === 'devis') {
    const date = local(i.debut).date;
    return `${i.quantite} personnes · ${longDay(date)}${i.note ? ` · « ${i.note} »` : ''}`;
  }
  const extra = [
    ...(i.demandesParticulieres.length ? [i.demandesParticulieres.map((g) => TAG[g] ?? g).join(', ')] : []),
    ...(i.note ? [`« ${i.note} »`] : []),
  ];
  // A table's day and time are already in the "Quand" column.
  const main = i.type === 'table' ? `${i.quantite} couverts · ${i.heure < '16:00' ? 'midi' : 'soir'}` : i.detail;
  return [main, ...extra].join(' · ');
}

function doneText(i: Item): string | null {
  switch (i.statut) {
    case 'confirmee':
      if (i.montantCentimes === 0) return 'Acceptée · e-mail envoyé';
      if (i.type === 'chambre') return `Acompte payé en ligne · ${euros(i.montantCentimes / 100, 'fr')}`;
      if (i.type === 'panier') return 'Payé en ligne · à préparer';
      return `Payé en ligne · ${euros(i.montantCentimes / 100, 'fr')}`;
    case 'refusee':
      return 'Refusée · e-mail envoyé';
    case 'annulee':
      return 'Annulée';
    case 'traitee':
      return 'Traitée';
    default:
      return null;
  }
}

export default function Admin({ demo, rooms }: Props) {
  const today = parisToday();
  const [wide, setWide] = useState(false);
  const [tab, setTab] = useState<Tab>('todo');
  const [period, setPeriod] = useState<Period>('7j');
  const [data, setData] = useState<Overview | null>(null);
  const [error, setError] = useState('');
  const [ask, setAsk] = useState<Ask | null>(null);
  const [busy, setBusy] = useState<string | null>(null);
  // Requests handled from this tab stay in it (with their undo) until the tab or the period changes.
  const [recent, setRecent] = useState<string[]>([]);
  const tabRefs = useRef<(HTMLButtonElement | null)[]>([]);
  // Unsaved content edits: leaving the Contenu tab asks first.
  const contentDirty = useRef(false);

  function selectTab(k: Tab): boolean {
    if (tab === 'contenu' && k !== 'contenu' && contentDirty.current && !window.confirm('Vos modifications ne sont pas publiées. Les abandonner ?')) return false;
    if (k !== 'contenu') contentDirty.current = false;
    setTab(k);
    return true;
  }

  // Desktop opens on "Tout", mobile on "À traiter" (design/v2 README, decision 1).
  useEffect(() => {
    const mq = window.matchMedia(WIDE);
    setWide(mq.matches);
    setTab(mq.matches ? 'all' : 'todo');
    const change = (e: MediaQueryListEvent) => setWide(e.matches);
    mq.addEventListener('change', change);
    return () => mq.removeEventListener('change', change);
  }, []);

  async function load(p: Period, quiet = false) {
    if (!quiet) {
      setError('');
      setData(null);
    }
    try {
      const res = await fetch(`/api/gestion/demandes?periode=${p}`, { cache: 'no-store' });
      if (res.status === 401 || res.status === 403 || res.redirected) {
        setError('Accès réservé au commerçant : reconnectez-vous.');
        return;
      }
      if (!res.ok) throw new Error(String(res.status));
      setData((await res.json()) as Overview);
    } catch {
      setError('Impossible de charger les demandes. Vérifiez la connexion et réessayez.');
    }
  }

  useEffect(() => {
    void load(period);
  }, [period]);

  useEffect(() => setRecent([]), [tab, period]);

  async function setStatus(id: string, statut: string) {
    setBusy(id);
    setError('');
    try {
      const res = await fetch(`/api/gestion/demandes/${id}/statut`, {
        method: 'POST',
        headers: { 'Content-Type': 'application/json' },
        body: JSON.stringify({ statut }),
      });
      if (res.ok) {
        setAsk(null);
        setRecent((ids) => (ids.includes(id) ? ids : [...ids, id]));
        setData((cur) => cur && { ...cur, demandes: cur.demandes.map((i) => (i.id === id ? { ...i, statut } : i)) });
        void load(period, true); // Tiles follow (a refused table frees its covers).
      } else if (res.status === 409 || res.status === 400) {
        setError('Cette demande a changé entre-temps : la liste a été rechargée.');
        setAsk(null);
        await load(period, true);
      } else {
        setError("L'opération n'a pas abouti. Réessayez.");
      }
    } catch {
      setError('Pas de connexion. Réessayez dans un instant.');
    }
    setBusy(null);
  }

  async function resetDemo() {
    if (!window.confirm('Effacer toutes les réservations de la démo et recharger le jeu d’essai ?')) return;
    setBusy('reset');
    const res = await fetch('/api/gestion/demo/reset', { method: 'POST' }).catch(() => null);
    setBusy(null);
    if (res?.status === 204) {
      window.dispatchEvent(new Event('admin:reset'));
      await load(period);
    } else setError('La réinitialisation a échoué.');
  }

  const items = data?.demandes ?? [];
  const todo = items.filter(isTodo).length;
  const content = tab === 'contenu';
  const count = (k: Tab) => (k === 'todo' ? todo : k === 'all' ? items.length : items.filter((i) => i.type === k).length);
  const shown = items.filter((i) => (tab === 'all' ? true : tab === 'todo' ? isTodo(i) || recent.includes(i.id) : i.type === tab));

  function onTabKey(e: KeyboardEvent, index: number) {
    const keys: Record<string, number> = wide
      ? { ArrowDown: 1, ArrowUp: -1 }
      : { ArrowRight: 1, ArrowLeft: -1, ArrowDown: 2, ArrowUp: -2 };
    const step = keys[e.key];
    if (step === undefined) return;
    e.preventDefault();
    const next = (index + step + TABS.length) % TABS.length;
    if (selectTab(TABS[next]!.k)) tabRefs.current[next]?.focus();
  }

  function actions(i: Item) {
    const first = i.nom.split(' ')[0];
    const asking = ask?.id === i.id ? ask : null;
    if (i.statut === 'demandee' && !asking) {
      return (
        <div class="grid grid-cols-2 gap-2 lg:flex">
          <button type="button" class="btn-primary min-h-12 text-[15px] lg:min-h-11 lg:w-auto lg:px-4" onClick={() => setAsk({ id: i.id, action: 'confirmee' })}>
            Accepter
          </button>
          <button type="button" class="btn-outline lg:min-h-11" onClick={() => setAsk({ id: i.id, action: 'refusee' })}>
            Refuser
          </button>
        </div>
      );
    }
    if (i.statut === 'demandee' && asking) {
      const what = i.type === 'table' ? `la table de ${hour(i.heure)} pour ${i.quantite}` : 'cette demande';
      return (
        <div class="flex flex-col gap-2 rounded-theme bg-soft p-3">
          <span class="text-[15px] leading-[22px]">
            {asking.action === 'confirmee' ? 'Accepter' : 'Refuser'} {what} ? {first} recevra un e-mail.
          </span>
          <div class="grid grid-cols-2 gap-2">
            <button type="button" class="btn-primary min-h-12 text-[15px] lg:min-h-11" disabled={busy === i.id} onClick={() => setStatus(i.id, asking.action)}>
              {asking.action === 'confirmee' ? 'Oui, accepter' : 'Oui, refuser'}
            </button>
            <button type="button" class="btn-outline lg:min-h-11" disabled={busy === i.id} onClick={() => setAsk(null)}>
              Annuler
            </button>
          </div>
        </div>
      );
    }
    if (i.statut === 'nouvelle') {
      return (
        <button type="button" class="btn-outline min-h-12 lg:min-h-11" disabled={busy === i.id} onClick={() => setStatus(i.id, 'traitee')}>
          Marquer comme traitée
        </button>
      );
    }
    const text = doneText(i);
    return (
      <div class="flex flex-wrap items-center gap-x-3 gap-y-1">
        {text && <span class={`text-[15px] font-semibold ${i.statut === 'refusee' || i.statut === 'annulee' ? 'text-muted' : 'text-accent'}`}>{text}</span>}
        {i.statut === 'traitee' && (
          <button type="button" class="inline-flex min-h-12 cursor-pointer items-center text-[15px] font-semibold text-accent underline lg:min-h-11" disabled={busy === i.id} onClick={() => setStatus(i.id, 'nouvelle')}>
            Remettre à traiter
          </button>
        )}
      </div>
    );
  }

  const when = (i: Item) => (i.type === 'devis' ? received(i, today) : hour(i.heure));
  const dayKey = (i: Item) => (i.type === 'devis' ? 'devis' : local(i.debut).date);
  const groupTitle = (key: string) =>
    key === 'devis'
      ? 'Demandes de devis'
      : key === today
        ? `Aujourd'hui · ${longDay(key)}`
        : key === addDays(today, 1)
          ? `Demain · ${longDay(key)}`
          : longDay(key);
  const groups: { key: string; items: Item[] }[] = [];
  for (const i of shown) {
    const key = dayKey(i);
    const g = groups.find((x) => x.key === key) ?? (groups.push({ key, items: [] }), groups[groups.length - 1]!);
    g.items.push(i);
  }
  groups.sort((a, b) => (a.key === 'devis' ? 1 : b.key === 'devis' ? -1 : 0));

  const tiles = data?.tuiles;
  const tomorrow = addDays(today, 1);
  const dayWord = (d: string) => (d === today ? "aujourd'hui" : d === tomorrow ? 'demain' : formatDay(d, 'fr', { weekday: 'long' }));
  const basketDay = tiles && dayWord(tiles.paniersDate);
  // With "Demain" the tiles are tomorrow's (I4): their labels say so.
  const onTomorrow = tiles?.date === tomorrow;

  return (
    <div class="flex flex-col gap-4 px-5 pt-[18px] pb-7 lg:mx-auto lg:grid lg:w-full lg:max-w-[1200px] lg:grid-cols-[220px_minmax(0,1fr)] lg:items-start lg:gap-10 lg:px-10 lg:pt-10">
      <div class="contents lg:sticky lg:top-6 lg:flex lg:flex-col lg:gap-4">
        <div class="flex flex-col gap-1 lg:hidden">
          <h1 class="m-0 text-[28px] leading-[34px]">{content ? 'Contenu du site' : 'Réservations et commandes'}</h1>
        </div>
        <div role="tablist" aria-label="Type de demande" aria-orientation={wide ? 'vertical' : 'horizontal'} class="order-3 grid grid-cols-2 gap-2 lg:order-none lg:flex lg:flex-col lg:gap-1.5">
          {TABS.map((tb, index) => {
            const selected = tab === tb.k;
            return (
              <button
                key={tb.k}
                ref={(el) => {
                  tabRefs.current[index] = el;
                }}
                type="button"
                role="tab"
                id={`tab-${tb.k}`}
                aria-selected={selected}
                aria-controls="admin-panel"
                tabIndex={selected ? 0 : -1}
                onClick={() => selectTab(tb.k)}
                onKeyDown={(e) => onTabKey(e, index)}
                class={`flex min-h-[52px] cursor-pointer items-center justify-between gap-2 rounded-theme border-[1.5px] px-3.5 text-[15px] font-semibold lg:min-h-12 ${
                  selected ? 'border-accent bg-accent text-on-accent' : 'border-field-line bg-surface text-ink'
                }`}
              >
                <span class="flex items-center gap-2">
                  {tb.k in KIND && <span aria-hidden="true" class={`size-2.5 shrink-0 rounded-full ring-2 ring-surface ${KIND[tb.k as Kind].dot}`} />}
                  {tb.label}
                </span>
                {tb.k === 'contenu' ? (
                  <svg width="18" height="18" viewBox="0 0 24 24" fill="none" stroke="currentColor" stroke-width="2" stroke-linecap="round" stroke-linejoin="round" aria-hidden="true">
                    <path d="M12 20h9M16.5 3.5a2.1 2.1 0 0 1 3 3L7 19l-4 1 1-4z" />
                  </svg>
                ) : (
                  <span class={`min-w-7 rounded-full px-2 py-0.5 text-center text-sm ${selected ? 'bg-on-accent/20' : 'bg-soft'}`}>{data ? count(tb.k) : '·'}</span>
                )}
              </button>
            );
          })}
        </div>
        <p class="order-last text-sm leading-5 text-muted lg:order-none">Annulation ou remboursement d'un achat payé : dans le tableau de bord Stripe.</p>
        {demo && (
          <button type="button" class="btn-outline order-last lg:order-none" disabled={busy === 'reset'} onClick={resetDemo}>
            Réinitialiser la démo
          </button>
        )}
      </div>

      <div class="contents lg:flex lg:flex-col lg:gap-6">
        {content && <h1 class="order-1 m-0 hidden text-4xl leading-[44px] lg:order-none lg:block">Contenu du site</h1>}
        <div class={`order-1 flex-col gap-3 lg:order-none lg:flex-row lg:items-end lg:justify-between lg:gap-6 ${content ? 'hidden' : 'flex'}`}>
          <div class="flex min-w-0 flex-col gap-1">
            <h1 class="m-0 hidden text-4xl leading-[44px] lg:block">Réservations et commandes</h1>
            <p aria-live="polite" class="min-h-6 text-[15px] font-semibold text-accent lg:text-[17px]">
              {data ? (todo ? `${todo} ${todo > 1 ? 'demandes à traiter' : 'demande à traiter'}` : 'Tout est traité') : ''}
            </p>
          </div>
          <div class="flex shrink-0 flex-col gap-1.5 lg:items-end">
            <span id="periode" class="text-sm text-muted first-letter:uppercase">
              Période : {data ? periodText(data) : '…'}
            </span>
            <div role="group" aria-labelledby="periode" class="grid grid-cols-2 gap-1.5 lg:flex">
              {PERIODS.map((p) => (
                <button
                  key={p.k}
                  type="button"
                  aria-pressed={period === p.k}
                  onClick={() => setPeriod(p.k)}
                  class={`min-h-12 cursor-pointer rounded-full border-[1.5px] px-4 text-[15px] font-semibold whitespace-nowrap lg:min-h-11 ${
                    period === p.k ? 'border-ink bg-ink text-bg' : 'border-field-line bg-surface text-ink'
                  }`}
                >
                  {p.label}
                </button>
              ))}
            </div>
          </div>
        </div>

        {tiles && !content && (
          <dl class="order-2 m-0 hidden grid-cols-4 gap-4 lg:order-none lg:grid">
            {[
              [onTomorrow ? 'Couverts demain midi' : 'Couverts ce midi', tiles.couvertsMidi],
              [onTomorrow ? 'Couverts demain soir' : 'Couverts ce soir', tiles.couvertsSoir],
              [`Arrivées chambres ${onTomorrow ? 'demain' : "aujourd'hui"}`, tiles.arriveesChambres],
              [`Paniers à préparer ${basketDay}`, tiles.paniersAPreparer],
            ].map(([label, n]) => (
              <div key={label} class="flex flex-col-reverse gap-1 rounded-theme border border-line bg-surface p-4">
                <dt class="text-sm text-muted">{label}</dt>
                <dd class="m-0 text-[32px] leading-9 font-bold">{n}</dd>
              </div>
            ))}
          </dl>
        )}

        <div id="admin-panel" role="tabpanel" aria-labelledby={`tab-${tab}`} class="order-4 flex flex-col gap-4 lg:order-none">
          {content && (
            <AdminContent
              onDirty={(d) => {
                contentDirty.current = d;
              }}
            />
          )}
          {!content && error && (
            <p role="alert" class="rounded-theme border border-line bg-surface p-3 text-sm">
              {error}
            </p>
          )}
          {!content && !data && !error && <p class="text-sm text-muted">Chargement…</p>}
          {!content && data && shown.length === 0 && <p class="text-[15px] text-muted">Rien sur cette période.</p>}

          {!content && data && shown.length > 0 && wide && (
            <table class="w-full border-separate border-spacing-0 overflow-hidden rounded-theme border border-line bg-surface text-[15px]">
              <thead>
                <tr class="text-left text-sm text-muted">
                  {['Quand', 'Type', 'Client', 'Détail', 'Suite à donner'].map((h) => (
                    <th key={h} scope="col" class="border-b border-line px-3 py-3 font-semibold">
                      {h}
                    </th>
                  ))}
                </tr>
              </thead>
              <tbody>
                {shown.map((i) => (
                  <tr key={i.id} class={isTodo(i) ? 'bg-soft/40' : ''}>
                    <td class="border-b border-line px-3 py-3.5 align-top whitespace-nowrap">
                      <div class="flex flex-col">
                        {i.type !== 'devis' && <span class="text-sm text-muted first-letter:uppercase">{shortDay(local(i.debut).date)}</span>}
                        <span class="font-bold">{when(i)}</span>
                      </div>
                    </td>
                    <td class="border-b border-line px-3 py-3.5 align-top">
                      <KindLabel kind={i.type} />
                    </td>
                    <td class="border-b border-line px-3 py-3.5 align-top">
                      <div class="flex flex-col">
                        <span class="font-semibold">{i.nom}</span>
                        <a href={telHref(i.telephone)} class="inline-flex min-h-11 items-center font-semibold whitespace-nowrap text-accent">
                          {i.telephone}
                        </a>
                      </div>
                    </td>
                    <td class="border-b border-line px-3 py-3.5 align-top leading-[22px] text-muted">{detail(i)}</td>
                    <td class="w-[260px] border-b border-line px-3 py-3.5 align-top">{actions(i)}</td>
                  </tr>
                ))}
              </tbody>
            </table>
          )}

          {!content && data && shown.length > 0 && !wide &&
            groups.map((g) => (
              <section key={g.key} class="flex flex-col gap-3" aria-labelledby={`g-${g.key}`}>
                <h2 id={`g-${g.key}`} class="m-0 font-sans text-base font-bold first-letter:uppercase">
                  {groupTitle(g.key)}
                </h2>
                <ul class="flex flex-col gap-3">
                  {g.items.map((i) => (
                    <li key={i.id} class={`flex flex-col gap-2.5 rounded-theme bg-surface p-4 ${isTodo(i) ? 'border-2 border-accent' : 'border border-line'}`}>
                      <div class="flex items-baseline justify-between gap-2">
                        <span class="text-lg font-bold">{when(i)}</span>
                        <KindLabel kind={i.type} />
                      </div>
                      <div class="flex flex-col gap-0.5">
                        <span class="text-base font-semibold">{i.nom}</span>
                        <span class="text-sm leading-5 text-muted">{detail(i)}</span>
                      </div>
                      <a href={telHref(i.telephone)} class="flex min-h-12 items-center text-[15px] font-semibold text-accent">
                        Appeler {i.telephone}
                      </a>
                      {actions(i)}
                    </li>
                  ))}
                </ul>
              </section>
            ))}

          {rooms && tab === 'chambre' && (
            <div class="-mx-5 lg:mx-0 lg:[&>section]:px-0">
              <AdminRooms />
            </div>
          )}
        </div>
      </div>
    </div>
  );
}
