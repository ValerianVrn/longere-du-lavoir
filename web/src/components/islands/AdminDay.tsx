import { useEffect, useState } from 'preact/hooks';
import { addDays, formatDay, parisToday } from '../../lib/paris';
import { euros, hour } from '../../lib/format';

type Item = {
  id: string;
  type: 'table' | 'chambre' | 'panier' | 'evenement';
  statut: string;
  heure: string;
  quantite: number;
  detail: string;
  nom: string;
  telephone: string;
  demandesParticulieres: string[];
  note: string | null;
  montantCentimes: number;
};
type Day = { date: string; aTraiter: number; demandes: Item[] };
type Pending = { id: string; action: 'confirmee' | 'refusee' };

interface Props {
  demo: boolean;
}

const KIND: Record<Item['type'], string> = { table: 'Table', chambre: 'Arrivée chambre', panier: 'Panier', evenement: 'Soirée' };
const TAG: Record<string, string> = { 'chaise-haute': 'chaise haute', poussette: 'poussette', 'fauteuil-roulant': 'fauteuil roulant' };

function statusText(item: Item): string | null {
  switch (item.statut) {
    case 'confirmee':
      if (item.montantCentimes === 0) return 'Acceptée · e-mail envoyé';
      return `${item.type === 'chambre' ? 'Acompte payé' : 'Payé en ligne'} · ${euros(item.montantCentimes / 100, 'fr')}`;
    case 'refusee':
      return 'Refusée · e-mail envoyé';
    case 'annulee':
      return 'Annulée';
    default:
      return null;
  }
}

export default function AdminDay({ demo }: Props) {
  const today = parisToday();
  const [date, setDate] = useState(today);
  const [day, setDay] = useState<Day | null>(null);
  const [error, setError] = useState('');
  const [pending, setPending] = useState<Pending | null>(null);
  const [busy, setBusy] = useState(false);
  const [done, setDone] = useState<Record<string, string>>({});

  async function load(d: string) {
    setError('');
    setDay(null);
    try {
      const res = await fetch(`/api/gestion/demandes?date=${d}`, { cache: 'no-store' });
      if (res.status === 401 || res.status === 403 || res.redirected) {
        setError('Accès réservé au commerçant : reconnectez-vous.');
        return;
      }
      if (!res.ok) throw new Error(String(res.status));
      setDay((await res.json()) as Day);
    } catch {
      setError('Impossible de charger les demandes. Vérifiez la connexion et réessayez.');
    }
  }

  useEffect(() => {
    void load(date);
  }, [date]);

  async function confirm(p: Pending) {
    setBusy(true);
    try {
      const res = await fetch(`/api/gestion/demandes/${p.id}/statut`, {
        method: 'POST',
        headers: { 'Content-Type': 'application/json' },
        body: JSON.stringify({ statut: p.action }),
      });
      if (res.ok) {
        setDone((d) => ({ ...d, [p.id]: p.action }));
        setPending(null);
        setDay((cur) =>
          cur && {
            ...cur,
            aTraiter: Math.max(0, cur.aTraiter - 1),
            demandes: cur.demandes.map((i) => (i.id === p.id ? { ...i, statut: p.action } : i)),
          },
        );
      } else if (res.status === 409) {
        setError('Cette demande a changé entre-temps : la liste a été rechargée.');
        setPending(null);
        await load(date);
      } else {
        setError("L'opération n'a pas abouti. Réessayez.");
      }
    } catch {
      setError('Pas de connexion. Réessayez dans un instant.');
    }
    setBusy(false);
  }

  async function resetDemo() {
    if (!window.confirm('Effacer toutes les réservations de la démo et recharger le jeu d’essai ?')) return;
    setBusy(true);
    const res = await fetch('/api/gestion/demo/reset', { method: 'POST' });
    setBusy(false);
    if (res.status === 204) {
      setDone({});
      window.dispatchEvent(new Event('admin:reset'));
      await load(date);
    } else setError('La réinitialisation a échoué.');
  }

  const label =
    (date === today ? "Aujourd'hui, " : '') + formatDay(date, 'fr', { weekday: 'long', day: 'numeric', month: 'long' });
  const todo = day?.aTraiter ?? 0;

  return (
    <div class="flex flex-col gap-4 px-5 pt-[18px] pb-7">
      <h1 class="m-0 text-[28px] leading-[34px]">Demandes du jour</h1>
      <div class="flex items-center justify-between gap-2 rounded-theme border border-line bg-surface p-1">
        <button type="button" aria-label="Jour précédent" onClick={() => setDate(addDays(date, -1))} class="flex size-11 cursor-pointer items-center justify-center">
          <svg width="22" height="22" viewBox="0 0 24 24" fill="none" stroke="currentColor" stroke-width="2" aria-hidden="true"><path d="M15 18l-6-6 6-6" /></svg>
        </button>
        <span class="text-[15px] font-semibold first-letter:uppercase">{label}</span>
        <button type="button" aria-label="Jour suivant" onClick={() => setDate(addDays(date, 1))} class="flex size-11 cursor-pointer items-center justify-center">
          <svg width="22" height="22" viewBox="0 0 24 24" fill="none" stroke="currentColor" stroke-width="2" aria-hidden="true"><path d="M9 18l6-6-6-6" /></svg>
        </button>
      </div>
      <p aria-live="polite" class="text-[15px] font-semibold text-accent">
        {day ? (todo ? `${todo} ${todo > 1 ? 'demandes à traiter' : 'demande à traiter'}` : "Tout est traité pour aujourd'hui") : ''}
      </p>
      {error && (
        <p role="alert" class="rounded-theme border border-line bg-surface p-3 text-sm">
          {error}
        </p>
      )}
      {!day && !error && <p class="text-sm text-muted">Chargement…</p>}
      {day && day.demandes.length === 0 && <p class="text-[15px] text-muted">Aucune réservation ce jour-là.</p>}
      <ul class="flex flex-col gap-3">
        {day?.demandes.map((r) => {
          const isPending = r.statut === 'demandee';
          const asking = pending?.id === r.id;
          const first = r.nom.split(' ')[0];
          const text = done[r.id] ? (done[r.id] === 'confirmee' ? 'Acceptée · e-mail envoyé' : 'Refusée · e-mail envoyé') : statusText(r);
          return (
            <li
              key={r.id}
              class={`flex flex-col gap-2.5 rounded-theme bg-surface p-4 ${isPending ? 'border-2 border-accent' : 'border border-line'}`}
            >
              <div class="flex items-baseline justify-between gap-2">
                <span class="text-lg font-bold">{hour(r.heure, 'fr')}</span>
                <span class="rounded-full bg-soft px-2.5 py-1 text-[13px] font-semibold">{KIND[r.type]}</span>
              </div>
              <div class="flex flex-col gap-0.5">
                <span class="text-base font-semibold">{r.nom}</span>
                <span class="text-sm leading-5 text-muted">{r.detail}</span>
                {r.demandesParticulieres.length > 0 && (
                  <span class="text-sm leading-5">Demandes : {r.demandesParticulieres.map((g) => TAG[g] ?? g).join(', ')}</span>
                )}
                {r.note && <span class="text-sm leading-5">« {r.note} »</span>}
              </div>
              <a href={`tel:${r.telephone.replace(/[^\d+]/g, '')}`} class="flex min-h-11 items-center text-[15px] font-semibold text-accent">
                Appeler {r.telephone}
              </a>
              {isPending && !asking && (
                <div class="grid grid-cols-2 gap-2">
                  <button type="button" class="btn-primary min-h-12 text-[15px]" onClick={() => setPending({ id: r.id, action: 'confirmee' })}>
                    Accepter
                  </button>
                  <button type="button" class="btn-outline" onClick={() => setPending({ id: r.id, action: 'refusee' })}>
                    Refuser
                  </button>
                </div>
              )}
              {isPending && asking && (
                <div class="flex flex-col gap-2 rounded-theme bg-soft p-3">
                  <span class="text-[15px] leading-[22px]">
                    {pending.action === 'confirmee' ? 'Accepter' : 'Refuser'} {r.type === 'table' ? `la table de ${hour(r.heure, 'fr')} pour ${r.quantite}` : 'cette demande'} ? {first} recevra un e-mail.
                  </span>
                  <div class="grid grid-cols-2 gap-2">
                    <button type="button" class="btn-primary min-h-12 text-[15px]" disabled={busy} onClick={() => confirm(pending)}>
                      {pending.action === 'confirmee' ? 'Oui, accepter' : 'Oui, refuser'}
                    </button>
                    <button type="button" class="btn-outline" disabled={busy} onClick={() => setPending(null)}>
                      Annuler
                    </button>
                  </div>
                </div>
              )}
              {!isPending && text && <span class={`text-[15px] font-semibold ${r.statut === 'refusee' || r.statut === 'annulee' ? 'text-muted' : 'text-accent'}`}>{text}</span>}
            </li>
          );
        })}
      </ul>
      {demo && (
        <button type="button" class="btn-outline mt-4" disabled={busy} onClick={resetDemo}>
          Réinitialiser la démo
        </button>
      )}
    </div>
  );
}
