import { useEffect, useState } from 'preact/hooks';
import { addDays, formatDay, parisToday } from '../../lib/paris';

type Block = { id: string; debut: string; fin: string };
type Room = { id: string; titre: string; ical: string | null; blocages: Block[] };

const day = (d: string) => formatDay(d, 'fr', { weekday: 'short', day: 'numeric', month: 'short' });

/** Merchant page, French only: block room dates (A4), unblock, copy each room's iCal link (T4). */
export default function AdminRooms() {
  const today = parisToday();
  const [rooms, setRooms] = useState<Room[] | null>(null);
  const [room, setRoom] = useState('');
  const [from, setFrom] = useState(today);
  const [to, setTo] = useState(addDays(today, 1));
  const [message, setMessage] = useState('');
  const [error, setError] = useState('');
  const [busy, setBusy] = useState(false);
  const [unblock, setUnblock] = useState<string | null>(null);
  const [copied, setCopied] = useState<string | null>(null);

  async function load() {
    try {
      const res = await fetch('/api/gestion/chambres', { cache: 'no-store' });
      if (res.status === 401 || res.status === 403 || res.redirected) return setError('Accès réservé au commerçant : reconnectez-vous.');
      if (!res.ok) throw new Error(String(res.status));
      const list = (await res.json()) as Room[];
      setRooms(list);
      setRoom((r) => r || list[0]?.id || '');
    } catch {
      setError('Impossible de charger les chambres. Réessayez.');
    }
  }

  useEffect(() => {
    void load();
  }, []);

  async function block(e: Event) {
    e.preventDefault();
    setBusy(true);
    setError('');
    setMessage('');
    try {
      const res = await fetch(`/api/gestion/chambres/${room}/blocages`, {
        method: 'POST',
        headers: { 'Content-Type': 'application/json' },
        body: JSON.stringify({ debut: from, fin: to }),
      });
      if (res.status === 201) {
        const name = rooms?.find((r) => r.id === room)?.titre ?? room;
        setMessage(`${name} : nuits du ${day(from)} au ${day(to)} bloquées.`);
        await load();
      } else if (res.status === 409) setError('Une de ces nuits est déjà réservée ou bloquée.');
      else if (res.status === 400) setError('Dates invalides : la fin doit suivre le début, dates à venir.');
      else setError("Le blocage n'a pas abouti. Réessayez.");
    } catch {
      setError('Pas de connexion. Réessayez dans un instant.');
    }
    setBusy(false);
  }

  async function confirmUnblock(id: string) {
    setBusy(true);
    setError('');
    const res = await fetch(`/api/gestion/demandes/${id}/statut`, {
      method: 'POST',
      headers: { 'Content-Type': 'application/json' },
      body: JSON.stringify({ statut: 'annulee' }),
    }).catch(() => null);
    setBusy(false);
    setUnblock(null);
    if (res?.ok) {
      setMessage('Dates débloquées.');
      await load();
    } else setError("Le déblocage n'a pas abouti. Réessayez.");
  }

  async function copy(r: Room) {
    if (!r.ical) return;
    try {
      await navigator.clipboard.writeText(r.ical);
      setCopied(r.id);
    } catch {
      window.prompt('Copiez ce lien :', r.ical);
    }
  }

  return (
    <section class="flex flex-col gap-4 px-5 pt-8 pb-8" aria-labelledby="rooms-title">
      <h2 id="rooms-title" class="m-0 text-2xl">
        Chambres
      </h2>
      {error && (
        <p role="alert" class="rounded-theme border border-line bg-surface p-3 text-sm">
          {error}
        </p>
      )}
      <p role="status" class="text-sm font-semibold text-accent">
        {message}
      </p>

      <form class="flex flex-col gap-3 rounded-theme border border-line bg-surface p-4" onSubmit={block}>
        <h3 class="m-0 font-sans text-base font-semibold">Bloquer des dates</h3>
        <label class="label">
          Chambre
          <select class="field" value={room} onChange={(e) => setRoom((e.currentTarget as HTMLSelectElement).value)}>
            {rooms?.map((r) => (
              <option key={r.id} value={r.id}>
                {r.titre}
              </option>
            ))}
          </select>
        </label>
        <div class="grid grid-cols-2 gap-2">
          <label class="label">
            Première nuit
            <input
              class="field"
              type="date"
              required
              min={today}
              value={from}
              onInput={(e) => {
                const v = (e.currentTarget as HTMLInputElement).value;
                setFrom(v);
                if (to <= v) setTo(addDays(v, 1));
              }}
            />
          </label>
          <label class="label">
            Jour de reprise
            <input class="field" type="date" required min={addDays(from, 1)} value={to} onInput={(e) => setTo((e.currentTarget as HTMLInputElement).value)} />
          </label>
        </div>
        <p class="text-[13px] text-muted">Les nuits bloquées disparaissent du calendrier du site et du flux iCal (Booking, Airbnb). Le jour de reprise reste libre.</p>
        <button type="submit" class="btn-primary" disabled={busy || !room}>
          Bloquer ces nuits
        </button>
      </form>

      {rooms?.map((r) => (
        <div key={r.id} class="flex flex-col gap-2 rounded-theme border border-line bg-surface p-4">
          <h3 class="m-0 font-sans text-base font-semibold">{r.titre}</h3>
          {r.blocages.length === 0 && <p class="text-sm text-muted">Aucune date bloquée.</p>}
          <ul class="flex flex-col gap-2">
            {r.blocages.map((b) => (
              <li key={b.id} class="flex flex-col gap-2">
                <div class="flex items-center justify-between gap-2">
                  <span class="text-[15px]">
                    Du {day(b.debut)} au {day(b.fin)}
                  </span>
                  {unblock !== b.id && (
                    <button type="button" class="min-h-11 cursor-pointer px-2 text-sm font-semibold text-accent" onClick={() => setUnblock(b.id)}>
                      Débloquer
                    </button>
                  )}
                </div>
                {unblock === b.id && (
                  <div class="flex flex-col gap-2 rounded-theme bg-soft p-3">
                    <span class="text-sm">Remettre ces nuits en vente ?</span>
                    <div class="grid grid-cols-2 gap-2">
                      <button type="button" class="btn-primary min-h-12 text-[15px]" disabled={busy} onClick={() => confirmUnblock(b.id)}>
                        Oui, débloquer
                      </button>
                      <button type="button" class="btn-outline" disabled={busy} onClick={() => setUnblock(null)}>
                        Annuler
                      </button>
                    </div>
                  </div>
                )}
              </li>
            ))}
          </ul>
          {r.ical ? (
            <button type="button" class="btn-outline mt-1 text-[15px]" onClick={() => copy(r)}>
              {copied === r.id ? 'Lien iCal copié' : 'Copier le lien iCal (Booking, Airbnb, Google Agenda)'}
            </button>
          ) : (
            <p class="text-[13px] text-muted">Flux iCal désactivé : le réglage ICAL_SECRET manque.</p>
          )}
        </div>
      ))}
    </section>
  );
}
