import { useEffect, useState } from 'preact/hooks';
import { formatDay } from '../../lib/paris';

type Quote = {
  id: string;
  statut: 'nouvelle' | 'traitee';
  date: string;
  nombre: number;
  nom: string;
  telephone: string;
  email: string;
  langue: 'fr' | 'en';
  message: string | null;
};

const day = (d: string) => formatDay(d, 'fr', { weekday: 'long', day: 'numeric', month: 'long' });

/** Merchant page, French only: group quote requests (P7, D2), marked as handled once answered. */
export default function AdminQuotes() {
  const [quotes, setQuotes] = useState<Quote[] | null>(null);
  const [error, setError] = useState('');
  const [busy, setBusy] = useState<string | null>(null);

  async function load() {
    setError('');
    try {
      const res = await fetch('/api/gestion/devis', { cache: 'no-store' });
      if (res.status === 401 || res.status === 403 || res.redirected) return setError('Accès réservé au commerçant : reconnectez-vous.');
      if (!res.ok) throw new Error(String(res.status));
      setQuotes((await res.json()) as Quote[]);
    } catch {
      setError('Impossible de charger les demandes de devis. Réessayez.');
    }
  }

  useEffect(() => {
    void load();
    // The demo reset (AdminDay) also reseeds the quote requests.
    const reload = () => void load();
    window.addEventListener('admin:reset', reload);
    return () => window.removeEventListener('admin:reset', reload);
  }, []);

  async function markDone(id: string) {
    setBusy(id);
    setError('');
    const res = await fetch(`/api/gestion/demandes/${id}/statut`, {
      method: 'POST',
      headers: { 'Content-Type': 'application/json' },
      body: JSON.stringify({ statut: 'traitee' }),
    }).catch(() => null);
    setBusy(null);
    if (res?.ok) setQuotes((list) => list && list.map((q) => (q.id === id ? { ...q, statut: 'traitee' } : q)));
    else if (res?.status === 409 || res?.status === 400) {
      setError('Cette demande a changé entre-temps : la liste a été rechargée.');
      await load();
    } else setError("L'opération n'a pas abouti. Réessayez.");
  }

  const todo = quotes?.filter((q) => q.statut === 'nouvelle').length ?? 0;

  return (
    <section class="flex flex-col gap-4 px-5 pt-8 pb-8" aria-labelledby="quotes-title">
      <h2 id="quotes-title" class="m-0 text-2xl">
        Demandes de devis
      </h2>
      <p aria-live="polite" class="text-[15px] font-semibold text-accent">
        {quotes ? (todo ? `${todo} ${todo > 1 ? 'demandes à traiter' : 'demande à traiter'}` : 'Aucune demande en attente') : ''}
      </p>
      {error && (
        <p role="alert" class="rounded-theme border border-line bg-surface p-3 text-sm">
          {error}
        </p>
      )}
      {!quotes && !error && <p class="text-sm text-muted">Chargement…</p>}
      {quotes && quotes.length === 0 && <p class="text-[15px] text-muted">Aucune demande de devis pour le moment.</p>}
      <ul class="flex flex-col gap-3">
        {quotes?.map((q) => {
          const fresh = q.statut === 'nouvelle';
          return (
            <li key={q.id} class={`flex flex-col gap-2.5 rounded-theme bg-surface p-4 ${fresh ? 'border-2 border-accent' : 'border border-line'}`}>
              <div class="flex items-baseline justify-between gap-2">
                <span class="text-lg font-bold first-letter:uppercase">{day(q.date)}</span>
                <span class="shrink-0 rounded-full bg-soft px-2.5 py-1 text-[13px] font-semibold">Groupe · {q.nombre} pers.</span>
              </div>
              <div class="flex flex-col gap-0.5">
                <span class="text-base font-semibold">
                  {q.nom}
                  {q.langue === 'en' && <span class="font-normal text-muted"> · en anglais</span>}
                </span>
                {q.message ? (
                  <span class="text-sm leading-5 whitespace-pre-line">« {q.message} »</span>
                ) : (
                  <span class="text-sm leading-5 text-muted">Message effacé après la date (données personnelles).</span>
                )}
              </div>
              <div class="flex flex-wrap gap-x-5">
                <a href={`tel:${q.telephone.replace(/[^\d+]/g, '')}`} class="flex min-h-11 items-center text-[15px] font-semibold text-accent">
                  Appeler {q.telephone}
                </a>
                <a href={`mailto:${q.email}`} class="flex min-h-11 items-center text-[15px] font-semibold text-accent break-all">
                  Écrire à {q.email}
                </a>
              </div>
              {fresh ? (
                <button type="button" class="btn-outline" disabled={busy === q.id} onClick={() => markDone(q.id)}>
                  Marquer comme traitée
                </button>
              ) : (
                <span class="text-[15px] font-semibold text-muted">Traitée</span>
              )}
            </li>
          );
        })}
      </ul>
    </section>
  );
}
