import { useEffect, useState } from 'preact/hooks';
import { euros } from '../../lib/format';
import { fill } from '../../lib/fill';
import { addDays, formatDay, parisToday, weekdayIndex } from '../../lib/paris';
import { ContactFields, FieldError, Required, Star, contactErrors, focusFirst, serverErrors, without, type Errors } from './form';

type Lang = 'fr' | 'en';
type Strings = Record<string, string>;
type Month = { mois: string; nuits: { date: string; libre: boolean }[] };

interface Props {
  lang: Lang;
  t: Strings;
  room: { id: string; prixNuit: number; acomptePct: number; capacite: number };
  phone: { href: string; label: string };
  demo: boolean;
  cgvHref: string;
}

const MAX_NIGHTS = 14;
const MONTHS_AHEAD = 12;

function addMonths(ym: string, n: number): string {
  const [y, m] = ym.split('-').map(Number) as [number, number];
  const d = new Date(Date.UTC(y, m - 1 + n, 1));
  return d.toISOString().slice(0, 7);
}

function nightsBetween(from: string, to: string): string[] {
  const list: string[] = [];
  for (let d = from; d < to; d = addDays(d, 1)) list.push(d);
  return list;
}

/** Display only: the server computes the amount charged (same rule, in cents). */
function price(nights: number, perNight: number, pct: number) {
  const total = Math.round(nights * perNight * 100);
  const deposit = Math.round((total * pct) / 100);
  return { total: total / 100, deposit: deposit / 100, balance: (total - deposit) / 100 };
}

export default function RoomBooking({ lang, t, room, phone, demo, cgvHref }: Props) {
  const today = parisToday();
  const firstMonth = today.slice(0, 7);
  const [month, setMonth] = useState(firstMonth);
  const [free, setFree] = useState<Record<string, boolean>>({});
  const [loaded, setLoaded] = useState<Record<string, boolean>>({});
  const [loadError, setLoadError] = useState(false);
  const [arr, setArr] = useState<string | null>(null);
  const [dep, setDep] = useState<string | null>(null);
  const [status, setStatus] = useState<'idle' | 'sending'>('idle');
  const [error, setError] = useState('');
  const [tooLong, setTooLong] = useState(false);
  const [guests, setGuests] = useState(Math.min(2, room.capacite));
  const [errors, setErrors] = useState<Errors>({});

  async function load(ym: string, force = false) {
    if (loaded[ym] && !force) return;
    setLoadError(false);
    try {
      const res = await fetch(`/api/disponibilites/chambres/${room.id}?mois=${ym}`);
      if (!res.ok) throw new Error(String(res.status));
      const data = (await res.json()) as Month;
      setFree((f) => ({ ...f, ...Object.fromEntries(data.nuits.map((n) => [n.date, n.libre])) }));
      setLoaded((l) => ({ ...l, [ym]: true }));
    } catch {
      setLoadError(true);
    }
  }

  useEffect(() => {
    void load(month);
  }, [month]);

  const stayFree = (from: string, to: string) => nightsBetween(from, to).every((d) => free[d] === true);
  const canDepart = (d: string) => !!arr && !dep && d > arr && nightsBetween(arr, d).length <= MAX_NIGHTS && stayFree(arr, d);

  function pick(d: string) {
    setError('');
    setTooLong(false);
    if (arr && !dep && d > arr) {
      if (canDepart(d)) {
        setDep(d);
        setErrors((e) => without(e, 'dates'));
        return;
      }
      if (stayFree(arr, d) && nightsBetween(arr, d).length > MAX_NIGHTS) setTooLong(true);
    }
    if (free[d]) {
      setArr(d);
      setDep(null);
    }
  }

  const nights = arr && dep ? nightsBetween(arr, dep).length : 0;
  const p = price(nights, room.prixNuit, room.acomptePct);
  const shortDay = (d: string) => formatDay(d, lang, { weekday: 'short', day: 'numeric', month: 'long' });

  async function submit(event: Event) {
    event.preventDefault();
    const form = event.currentTarget as HTMLFormElement;
    const data = new FormData(form);
    const found: Errors = { ...(arr && dep ? {} : { dates: t['chambre.errDates']! }), ...contactErrors(data, t) };
    setErrors(found);
    if (!arr || !dep || Object.keys(found).length) {
      focusFirst(form, found, ['dates', 'nom', 'telephone', 'email']);
      return;
    }
    setStatus('sending');
    setError('');
    try {
      const res = await fetch('/api/reservations/chambres', {
        method: 'POST',
        headers: { 'Content-Type': 'application/json' },
        body: JSON.stringify({
          chambre: room.id,
          arrivee: arr,
          depart: dep,
          personnes: guests,
          nom: data.get('nom'),
          telephone: data.get('telephone'),
          email: data.get('email'),
          langue: lang,
          website: data.get('website'),
        }),
      });
      if (res.status === 201) {
        location.assign(((await res.json()) as { url: string }).url);
        return;
      }
      const fields = res.status === 400 ? await serverErrors(res, t) : {};
      if (Object.keys(fields).length) {
        setErrors(fields);
        setStatus('idle');
        focusFirst(form, fields, ['nom', 'telephone', 'email']);
        return;
      }
      setError(res.status === 409 ? t['chambre.error409']! : res.status === 429 ? t['reserver.error429']! : res.status === 502 ? t['panier.error502']! : t['form.error']!);
      if (res.status === 409) {
        setArr(null);
        setDep(null);
        setLoaded({});
        await load(month, true);
      }
    } catch {
      setError(t['form.errorNetwork']!);
    }
    setStatus('idle');
  }

  // Calendar cells for the month shown (Monday first).
  const first = `${month}-01`;
  const days: string[] = [];
  for (let d = first; d.startsWith(month); d = addDays(d, 1)) days.push(d);
  const lead = weekdayIndex(first);
  const weekdays = t['chambre.weekdays']!.split(',');
  const monthLabel = formatDay(first, lang, { month: 'long', year: 'numeric' });

  return (
    <form class="flex flex-col gap-5 px-5 pt-6 pb-7" onSubmit={submit} noValidate>
      <Required t={t} />
      <section
        class="flex flex-col gap-3 rounded-theme border border-line bg-surface p-4"
        aria-labelledby="cal-title"
        aria-describedby={errors.dates ? 'err-dates' : undefined}
      >
        <h2 id="cal-title" class="m-0 font-sans text-base font-semibold">
          {t['chambre.calendar']}
          <Star />
        </h2>
        <div class="flex items-center justify-between">
          <button
            type="button"
            class="flex size-11 cursor-pointer items-center justify-center rounded-full disabled:opacity-30"
            aria-label={t['chambre.prevMonth']}
            disabled={month <= firstMonth}
            onClick={() => setMonth((m) => addMonths(m, -1))}
          >
            <svg width="20" height="20" viewBox="0 0 24 24" fill="none" stroke="currentColor" stroke-width="2" aria-hidden="true">
              <path d="M15 18l-6-6 6-6" />
            </svg>
          </button>
          <span class="font-semibold first-letter:uppercase" aria-live="polite">
            {monthLabel}
          </span>
          <button
            type="button"
            class="flex size-11 cursor-pointer items-center justify-center rounded-full disabled:opacity-30"
            aria-label={t['chambre.nextMonth']}
            disabled={month >= addMonths(firstMonth, MONTHS_AHEAD)}
            onClick={() => setMonth((m) => addMonths(m, 1))}
          >
            <svg width="20" height="20" viewBox="0 0 24 24" fill="none" stroke="currentColor" stroke-width="2" aria-hidden="true">
              <path d="M9 18l6-6-6-6" />
            </svg>
          </button>
        </div>
        {loadError && <p class="text-sm text-muted">{t['chambre.loadError']}</p>}
        <div class="grid grid-cols-7 gap-1 text-center" aria-busy={!loaded[month]} data-field="dates">
          {weekdays.map((w, i) => (
            <span key={`h${i}`} class="pb-1 text-xs font-semibold text-muted" aria-hidden="true">
              {w}
            </span>
          ))}
          {Array.from({ length: lead }, (_, i) => (
            <span key={`e${i}`} aria-hidden="true" />
          ))}
          {days.map((d) => {
            const past = d < today;
            const taken = !past && free[d] === false;
            const isEnd = d === arr || d === dep;
            const inside = !!arr && !!dep && d > arr && d < dep;
            const departOk = canDepart(d);
            const disabled = !loaded[month] || past || (taken && !departOk);
            const state = past ? t['chambre.past'] : taken ? t['chambre.taken'] : t['chambre.free'];
            const role = d === arr ? `, ${t['chambre.arrival']}` : d === dep ? `, ${t['chambre.departure']}` : taken && departOk ? `, ${t['chambre.departOk']}` : '';
            const style = isEnd
              ? 'border-accent bg-accent font-bold text-on-accent'
              : inside
                ? 'border-soft bg-soft text-ink'
                : past
                  ? 'border-transparent text-muted'
                  : taken
                    ? `border-transparent text-muted ${departOk ? '' : 'line-through'}`
                    : 'border-line bg-surface text-ink';
            return (
              <button
                type="button"
                key={d}
                disabled={disabled}
                aria-pressed={isEnd}
                aria-label={`${formatDay(d, lang, { weekday: 'long', day: 'numeric', month: 'long' })}, ${state}${role}`}
                onClick={() => pick(d)}
                class={`aspect-square min-h-11 cursor-pointer rounded-theme border text-[15px] font-medium disabled:cursor-not-allowed ${style}`}
              >
                {Number(d.slice(8))}
              </button>
            );
          })}
        </div>
        <span class="text-[13px] text-muted">{t['chambre.legend']}</span>
        <p class="text-sm" aria-live="polite">
          {tooLong ? (
            <>
              {fill(t['chambre.maxNights'], { n: MAX_NIGHTS })}{' '}
              <a href={phone.href} class="font-semibold text-accent">
                {phone.label}
              </a>
            </>
          ) : !arr ? (
            t['chambre.pickArrival']
          ) : !dep ? (
            t['chambre.pickDeparture']
          ) : (
            <span class="font-semibold first-letter:uppercase">{fill(t['chambre.stay'], { from: shortDay(arr), to: shortDay(dep) })}</span>
          )}
        </p>
        <FieldError name="dates" text={errors.dates} />
      </section>

      <div class="flex items-center justify-between">
        <div class="flex flex-col">
          <span id="guests-label" class="text-sm font-semibold">
            {t['chambre.guests']}
            <Star />
          </span>
          <span class="text-[13px] text-muted">{room.capacite > 1 ? fill(t['chambre.guestsMax'], { n: room.capacite }) : t['chambre.guestsMax1']}</span>
        </div>
        <div role="group" aria-labelledby="guests-label" class="flex items-center gap-1">
          <button
            type="button"
            aria-label={t['chambre.guestsLess']}
            disabled={guests <= 1}
            onClick={() => setGuests((n) => Math.max(1, n - 1))}
            class="size-12 cursor-pointer rounded-full border-[1.5px] border-field-line bg-surface text-[22px] text-ink disabled:opacity-40"
          >
            −
          </button>
          <output aria-live="polite" class="min-w-10 text-center text-xl font-bold">
            {guests}
          </output>
          <button
            type="button"
            aria-label={t['chambre.guestsMore']}
            disabled={guests >= room.capacite}
            onClick={() => setGuests((n) => Math.min(room.capacite, n + 1))}
            class="size-12 cursor-pointer rounded-full border-[1.5px] border-field-line bg-surface text-[22px] text-ink disabled:opacity-40"
          >
            +
          </button>
        </div>
      </div>

      {nights > 0 && (
        <section class="flex flex-col gap-2 rounded-theme border border-line bg-surface p-4 text-[15px]">
          <span class="font-semibold first-letter:uppercase">
            {fill(t['chambre.stay'], { from: shortDay(arr!), to: shortDay(dep!) })} · {guests > 1 ? fill(t['chambre.summaryGuests'], { n: guests }) : t['chambre.summaryGuest1']}
          </span>
          <div class="flex justify-between">
            <span>{fill(nights > 1 ? t['chambre.nights'] : t['chambre.night1'], { n: nights, prix: euros(room.prixNuit, lang) })}</span>
            <span class="font-semibold">{euros(p.total, lang)}</span>
          </div>
          <div class="flex justify-between font-semibold">
            <span>{fill(t['chambre.deposit'], { pct: room.acomptePct })}</span>
            <span>{euros(p.deposit, lang)}</span>
          </div>
          <div class="flex justify-between text-muted">
            <span>{t['chambre.balance']}</span>
            <span>{euros(p.balance, lang)}</span>
          </div>
        </section>
      )}

      <fieldset class="flex flex-col gap-3">
        <legend class="mb-2 text-sm font-semibold">{t['chambre.contact']}</legend>
        <ContactFields t={t} errors={errors} onEdit={(name) => setErrors((e) => without(e, name))} />
      </fieldset>

      <div class="hp" aria-hidden="true">
        <label>
          {t['form.honeypot']}
          <input type="text" name="website" tabIndex={-1} autocomplete="off" />
        </label>
      </div>

      <div class="flex flex-col gap-2">
        {error && (
          <p role="alert" class="rounded-theme border border-line bg-surface p-3 text-sm">
            {error}
          </p>
        )}
        <button type="submit" class="btn-primary" disabled={status === 'sending'}>
          {status === 'sending' ? t['panier.redirecting'] : nights ? fill(t['chambre.pay'], { montant: euros(p.deposit, lang) }) : t['chambre.payNoDates']}
        </button>
        <p class="text-center text-[13px] leading-[18px] text-muted">
          {t['chambre.info']}
          {demo ? ` ${t['panier.testMode']}` : ''}. {t['chambre.cancelPolicy']}{' '}
          {t['cgv.accept']}{' '}
          <a href={cgvHref} class="font-semibold text-accent underline">
            {t['cgv.link']}
          </a>
          .
        </p>
      </div>
    </form>
  );
}
