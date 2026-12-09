import { useEffect, useMemo, useState } from 'preact/hooks';
import { addDays, formatDay, parisToday, weekdayIndex } from '../../lib/paris';
import { hour } from '../../lib/format';

type Lang = 'fr' | 'en';
type Strings = Record<string, string>;
type Slot = { heure: string; restant: number };
type Availability = { date: string; ferme: boolean; services: { service: 'midi' | 'soir'; creneaux: Slot[] }[] };

interface Props {
  lang: Lang;
  t: Strings;
  /** Weekdays (0 = Monday) with at least one service. */
  openWeekdays: number[];
  closures: string[];
  phone: { href: string; label: string };
  homeHref: string;
  specialRequests: string[];
}

const DAYS_SHOWN = 6;
const MAX_COVERS = 12;

function fill(text: string, params: Record<string, string | number>): string {
  return Object.entries(params).reduce((s, [k, v]) => s.replaceAll(`{${k}}`, String(v)), text);
}

export default function TableBooking({ lang, t, openWeekdays, closures, phone, homeHref, specialRequests }: Props) {
  const days = useMemo(() => {
    const list: string[] = [];
    const today = parisToday();
    for (let i = 0; list.length < DAYS_SHOWN && i < 60; i++) {
      const d = addDays(today, i);
      if (openWeekdays.includes(weekdayIndex(d)) && !closures.includes(d)) list.push(d);
    }
    return list;
  }, [openWeekdays, closures]);

  const [day, setDay] = useState(days[0] ?? '');
  const [availability, setAvailability] = useState<Availability | null>(null);
  const [loadError, setLoadError] = useState(false);
  const [slot, setSlot] = useState<string | null>(null);
  const [covers, setCovers] = useState(2);
  const [tags, setTags] = useState<string[]>([]);
  const [status, setStatus] = useState<'idle' | 'sending' | 'sent'>('idle');
  const [error, setError] = useState('');
  const [sentName, setSentName] = useState('');
  // Late in the day, today has no slot left: open on the next day instead, until the visitor picks one.
  const [autoDay, setAutoDay] = useState(true);

  useEffect(() => {
    if (!day) return;
    let cancelled = false;
    setAvailability(null);
    setLoadError(false);
    fetch(`/api/disponibilites/tables?date=${day}`)
      .then((r) => (r.ok ? (r.json() as Promise<Availability>) : Promise.reject(new Error(String(r.status)))))
      .then((a) => {
        if (cancelled) return;
        const next = days[days.indexOf(day) + 1];
        if (autoDay && next && a.services.every((s) => s.creneaux.length === 0)) setDay(next);
        else setAvailability(a);
      })
      .catch(() => !cancelled && setLoadError(true));
    return () => {
      cancelled = true;
    };
  }, [day]);

  const slots = availability?.services.flatMap((s) => s.creneaux) ?? [];
  const chosen = slots.find((s) => s.heure === slot && s.restant >= covers) ? slot : null;
  const dayShort = (d: string) => formatDay(d, lang, { day: 'numeric', month: 'short' });
  const summary = chosen ? `${dayShort(day)}, ${hour(chosen, lang)}, ${fill(t['reserver.summaryCovers']!, { n: covers })}` : '';

  async function submit(event: Event) {
    event.preventDefault();
    const form = event.currentTarget as HTMLFormElement;
    if (!chosen || !form.reportValidity()) return;
    const data = new FormData(form);
    setStatus('sending');
    setError('');
    try {
      const res = await fetch('/api/reservations/tables', {
        method: 'POST',
        headers: { 'Content-Type': 'application/json' },
        body: JSON.stringify({
          date: day,
          heure: chosen,
          couverts: covers,
          nom: data.get('nom'),
          telephone: data.get('telephone'),
          email: data.get('email'),
          note: data.get('note') || null,
          demandesParticulieres: tags,
          langue: lang,
          website: data.get('website'),
        }),
      });
      if (res.status === 201) {
        setSentName(String(data.get('nom')));
        setStatus('sent');
        window.scrollTo({ top: 0 });
        return;
      }
      setError(res.status === 409 ? t['reserver.error409']! : res.status === 429 ? t['reserver.error429']! : t['form.error']!);
      if (res.status === 409) {
        setSlot(null);
        const a = await fetch(`/api/disponibilites/tables?date=${day}`).then((r) => r.json() as Promise<Availability>);
        setAvailability(a);
      }
    } catch {
      setError(t['form.errorNetwork']!);
    }
    setStatus('idle');
  }

  if (status === 'sent' && chosen) {
    return (
      <div class="flex flex-col gap-4 px-5 py-8" role="status">
        <div class="flex size-14 items-center justify-center rounded-full bg-accent text-on-accent" aria-hidden="true">
          <svg width="28" height="28" viewBox="0 0 24 24" fill="none" stroke="currentColor" stroke-width="2.5" stroke-linecap="round" stroke-linejoin="round">
            <path d="M20 6L9 17l-5-5" />
          </svg>
        </div>
        <h1 class="m-0 text-[28px] leading-[34px]">{t['reserver.sentTitle']}</h1>
        <div class="flex flex-col gap-1.5 rounded-theme border border-line bg-surface p-4 text-base">
          <span class="font-semibold first-letter:uppercase">
            {fill(t['reserver.sentAt']!, { day: formatDay(day, lang, { weekday: 'long', day: 'numeric', month: 'long' }), h: hour(chosen, lang) })}
          </span>
          <span>{fill(covers > 1 ? t['reserver.sentCovers']! : t['reserver.sentCover']!, { n: covers, nom: sentName })}</span>
          <span class="text-sm leading-5 text-muted">
            {tags.length
              ? fill(t['reserver.sentRequests']!, { list: tags.map((g) => t[`reserver.tag.${g}`]!.toLowerCase()).join(', ') })
              : t['reserver.sentNone']}
          </span>
        </div>
        <p class="text-[15px] leading-[22px] text-muted">{t['reserver.sentText']}</p>
        <p class="text-[15px] leading-[22px]">
          {t['reserver.sentChange']}{' '}
          <a href={phone.href} class="font-semibold text-accent">
            {phone.label}
          </a>
        </p>
        <a href={homeHref} class="btn-outline">
          {t['nav.home']}
        </a>
      </div>
    );
  }

  const chip = (on: boolean) =>
    on ? 'border-accent bg-accent text-on-accent' : 'border-field-line bg-surface text-ink';
  const fullChip = 'border-line bg-bg text-muted line-through cursor-not-allowed';

  return (
    <form class="flex flex-col gap-[22px] px-5 pt-[18px] pb-7" onSubmit={submit} noValidate={false}>
      <div class="flex flex-col gap-1">
        <h1 class="m-0 text-[28px] leading-[34px]">{t['reserver.h1']}</h1>
        <p class="text-sm leading-5 text-muted">{t['reserver.lead']}</p>
      </div>

      <fieldset class="flex flex-col gap-2">
        <legend class="mb-2 text-sm font-semibold">{t['reserver.day']}</legend>
        <div class="grid grid-cols-3 gap-2">
          {days.map((d) => (
            <button
              type="button"
              key={d}
              aria-pressed={d === day}
              onClick={() => {
                setAutoDay(false);
                setDay(d);
                setSlot(null);
              }}
              class={`flex min-h-12 cursor-pointer flex-col items-center justify-center rounded-theme border-[1.5px] py-1.5 text-[15px] font-semibold ${chip(d === day)}`}
            >
              <span class="text-[13px] font-medium first-letter:uppercase">{formatDay(d, lang, { weekday: 'short' })}</span>
              <span>{dayShort(d)}</span>
            </button>
          ))}
        </div>
      </fieldset>

      <fieldset class="flex flex-col gap-2" aria-busy={!availability && !loadError}>
        <legend class="mb-2 text-sm font-semibold">{t['reserver.time']}</legend>
        {loadError && <p class="text-sm text-muted">{t['reserver.loadError']}</p>}
        {!availability && !loadError && <p class="text-sm text-muted">{t['reserver.loading']}</p>}
        {availability?.ferme && <p class="text-sm text-muted">{t['reserver.closed']}</p>}
        {availability && !availability.ferme && slots.length === 0 && <p class="text-sm text-muted">{t['reserver.noSlot']}</p>}
        {availability?.services.map((s) => (
          <div key={s.service} class="flex flex-col gap-2">
            <span class="text-[13px] text-muted">{t[`reserver.${s.service}`]}</span>
            <div class="grid grid-cols-4 gap-2">
              {s.creneaux.map((c) => {
                const full = c.restant === 0;
                const tooSmall = !full && c.restant < covers;
                const disabled = full || tooSmall;
                const label = hour(c.heure, lang);
                return (
                  <button
                    type="button"
                    key={c.heure}
                    disabled={disabled}
                    aria-pressed={!disabled && c.heure === slot}
                    aria-label={
                      full
                        ? fill(t['reserver.fullAria']!, { h: label })
                        : tooSmall
                          ? fill(t['reserver.tooSmallAria']!, { h: label, n: covers })
                          : label
                    }
                    onClick={() => setSlot(c.heure)}
                    class={`min-h-12 cursor-pointer rounded-theme border-[1.5px] text-[15px] font-semibold ${disabled ? fullChip : chip(c.heure === slot)}`}
                  >
                    {label}
                  </button>
                );
              })}
            </div>
          </div>
        ))}
        {slots.length > 0 && <span class="text-[13px] text-muted">{t['reserver.fullLegend']}</span>}
      </fieldset>

      <div class="flex items-center justify-between">
        <span id="couverts-label" class="text-sm font-semibold">
          {t['reserver.covers']}
        </span>
        <div role="group" aria-labelledby="couverts-label" class="flex items-center gap-1">
          <button
            type="button"
            aria-label={t['reserver.less']}
            disabled={covers <= 1}
            onClick={() => setCovers((n) => Math.max(1, n - 1))}
            class="size-12 cursor-pointer rounded-full border-[1.5px] border-field-line bg-surface text-[22px] text-ink disabled:opacity-40"
          >
            −
          </button>
          <output aria-live="polite" class="min-w-11 text-center text-xl font-bold">
            {covers}
          </output>
          <button
            type="button"
            aria-label={t['reserver.more']}
            disabled={covers >= MAX_COVERS}
            onClick={() => setCovers((n) => Math.min(MAX_COVERS, n + 1))}
            class="size-12 cursor-pointer rounded-full border-[1.5px] border-field-line bg-surface text-[22px] text-ink disabled:opacity-40"
          >
            +
          </button>
        </div>
      </div>

      <fieldset class="flex flex-col gap-3">
        <legend class="mb-2 text-sm font-semibold">{t['reserver.contact']}</legend>
        <label class="label">
          {t['form.name']}
          <input class="field" type="text" name="nom" autocomplete="name" required maxLength={100} placeholder={t['form.placeholderName']} />
        </label>
        <label class="label">
          {t['form.phone']}
          <input class="field" type="tel" name="telephone" autocomplete="tel" required maxLength={30} placeholder={t['form.placeholderPhone']} />
        </label>
        <label class="label">
          {t['form.emailConfirm']}
          <input class="field" type="email" name="email" autocomplete="email" required maxLength={200} placeholder={t['form.placeholderEmail']} />
        </label>
      </fieldset>

      <fieldset class="flex flex-col gap-3">
        <legend class="mb-2 text-sm font-semibold">
          {t['reserver.requests']} <span class="font-normal text-muted">{t['form.optional']}</span>
        </legend>
        <div class="flex flex-wrap gap-2">
          {specialRequests.map((g) => {
            const on = tags.includes(g);
            return (
              <button
                type="button"
                key={g}
                aria-pressed={on}
                onClick={() => setTags((list) => (on ? list.filter((x) => x !== g) : [...list, g]))}
                class={`min-h-11 cursor-pointer rounded-full border-[1.5px] px-3.5 text-sm font-semibold ${chip(on)}`}
              >
                {t[`reserver.tag.${g}`]}
              </button>
            );
          })}
        </div>
        <label class="label">
          <span>
            {t['reserver.note']} <span class="text-muted">{t['form.optional']}</span>
          </span>
          <textarea class="field" name="note" rows={3} maxLength={500} placeholder={t['reserver.notePlaceholder']} aria-describedby="allergy-help" />
        </label>
        <p id="allergy-help" class="text-sm text-muted">
          {t['reserver.allergy']} :{' '}
          <a href={phone.href} class="inline-flex min-h-11 items-center font-semibold text-accent">
            {phone.label}
          </a>
        </p>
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
        <button type="submit" class="btn-primary" disabled={!chosen || status === 'sending'}>
          {status === 'sending' ? t['form.sending'] : chosen ? fill(t['reserver.submit']!, { summary }) : t['reserver.submitNoSlot']}
        </button>
        <p class="text-center text-[13px] leading-[18px] text-muted">{t['reserver.confirmInfo']}</p>
      </div>
    </form>
  );
}
