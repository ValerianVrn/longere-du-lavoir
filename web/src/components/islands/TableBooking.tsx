import { useEffect, useMemo, useState } from 'preact/hooks';
import { addDays, formatDay, parisToday, weekdayIndex } from '../../lib/paris';
import { hour } from '../../lib/format';
import { ContactFields, FieldError, Required, Star, contactErrors, focusFirst, serverErrors, without, type Errors } from './form';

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
  /** Group quote form, for more than maxCovers people (F5). */
  groupHref: string;
  /** Most covers in one booking (horaires.json couverts_max); the server checks it too. */
  maxCovers: number;
  specialRequests: string[];
}

const DAYS_SHOWN = 6;

function fill(text: string, params: Record<string, string | number>): string {
  return Object.entries(params).reduce((s, [k, v]) => s.replaceAll(`{${k}}`, String(v)), text);
}

export default function TableBooking({ lang, t, openWeekdays, closures, phone, homeHref, groupHref, maxCovers, specialRequests }: Props) {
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
  const [covers, setCovers] = useState(Math.min(2, maxCovers));
  const [tags, setTags] = useState<string[]>([]);
  const [status, setStatus] = useState<'idle' | 'sending' | 'sent'>('idle');
  const [error, setError] = useState('');
  const [errors, setErrors] = useState<Errors>({});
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
    const data = new FormData(form);
    const found: Errors = { ...(chosen ? {} : { slot: t['reserver.errSlot']! }), ...contactErrors(data, t) };
    setErrors(found);
    if (!chosen || Object.keys(found).length) {
      focusFirst(form, found, ['slot', 'nom', 'telephone', 'email']);
      return;
    }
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
      const fields = res.status === 400 ? await serverErrors(res, t) : {};
      if (Object.keys(fields).length) {
        setErrors(fields);
        setStatus('idle');
        focusFirst(form, fields, ['nom', 'telephone', 'email']);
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
      <div class="flex flex-col gap-4 px-5 py-8 lg:mx-auto lg:max-w-[640px] lg:gap-[18px] lg:px-0 lg:pt-16" role="status">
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

  const legend = 'mb-2 text-sm font-semibold lg:mb-2.5 lg:text-[17px] lg:font-bold';
  const errorBox = error && (
    <p role="alert" class="rounded-theme border border-line bg-surface p-3 text-sm">
      {error}
    </p>
  );
  const chip = (on: boolean) =>
    on ? 'border-accent bg-accent text-on-accent' : 'border-field-line bg-surface text-ink';
  const fullChip = 'border-line bg-bg text-muted line-through cursor-not-allowed';

  return (
    <form
      class="flex flex-col gap-[22px] px-5 pt-[18px] pb-7 lg:mx-auto lg:grid lg:w-full lg:max-w-[1200px] lg:grid-cols-[minmax(0,7fr)_minmax(0,4fr)] lg:items-start lg:gap-14 lg:px-10 lg:pt-10 lg:pb-0"
      onSubmit={submit}
      noValidate
    >
     <div class="contents lg:flex lg:flex-col lg:gap-8">
      <div class="flex flex-col gap-1 lg:gap-1.5">
        <h1 class="m-0 text-[28px] leading-[34px] lg:text-[44px] lg:leading-[50px]">{t['reserver.h1']}</h1>
        <p class="text-sm leading-5 text-muted lg:text-base lg:leading-6">{t['reserver.lead']}</p>
        <Required t={t} />
      </div>

      <fieldset class="flex flex-col gap-2">
        <legend class={legend}>
          {t['reserver.day']}
          <Star />
        </legend>
        <div class="grid grid-cols-3 gap-2 lg:grid-cols-6">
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
              class={`flex min-h-12 cursor-pointer flex-col items-center justify-center rounded-theme border-[1.5px] py-1.5 text-[15px] font-semibold lg:min-h-14 ${chip(d === day)}`}
            >
              <span class="text-[13px] font-medium first-letter:uppercase">{formatDay(d, lang, { weekday: 'short' })}</span>
              <span>{dayShort(d)}</span>
            </button>
          ))}
        </div>
      </fieldset>

      <fieldset class="flex flex-col gap-2" aria-busy={!availability && !loadError} data-field="slot" aria-describedby={errors.slot ? 'err-slot' : undefined}>
        <legend class={legend}>
          {t['reserver.time']}
          <Star />
        </legend>
        {loadError && <p class="text-sm text-muted">{t['reserver.loadError']}</p>}
        {!availability && !loadError && <p class="text-sm text-muted">{t['reserver.loading']}</p>}
        {availability?.ferme && <p class="text-sm text-muted">{t['reserver.closed']}</p>}
        {availability && !availability.ferme && slots.length === 0 && <p class="text-sm text-muted">{t['reserver.noSlot']}</p>}
        <div class="contents lg:grid lg:grid-cols-2 lg:gap-6">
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
                    onClick={() => {
                      setSlot(c.heure);
                      setErrors((e) => without(e, 'slot'));
                    }}
                    class={`min-h-12 cursor-pointer rounded-theme border-[1.5px] text-[15px] font-semibold ${disabled ? fullChip : chip(c.heure === slot)}`}
                  >
                    {label}
                  </button>
                );
              })}
            </div>
          </div>
        ))}
        </div>
        {slots.length > 0 && <span class="text-[13px] text-muted">{t['reserver.fullLegend']}</span>}
        <FieldError name="slot" text={errors.slot} />
      </fieldset>

      <div class="flex flex-col gap-2.5 lg:grid lg:grid-cols-[auto_minmax(0,1fr)] lg:items-center lg:gap-6">
        <div class="flex items-center justify-between lg:flex-col lg:items-start lg:gap-2.5">
          <span id="couverts-label" class="text-sm font-semibold lg:text-[17px] lg:font-bold">
            {t['reserver.covers']}
            <Star />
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
              disabled={covers >= maxCovers}
              onClick={() => setCovers((n) => Math.min(maxCovers, n + 1))}
              class="size-12 cursor-pointer rounded-full border-[1.5px] border-field-line bg-surface text-[22px] text-ink disabled:opacity-40"
            >
              +
            </button>
          </div>
        </div>
        <p
          aria-live="polite"
          class={`rounded-theme border-[1.5px] px-3.5 py-3 text-[15px] leading-[21px] ${covers >= maxCovers ? 'border-accent bg-accent text-on-accent' : 'border-line bg-surface text-ink'}`}
        >
          {fill(covers >= maxCovers ? t['reserver.groupsMax']! : t['reserver.groups']!, { n: maxCovers })}{' '}
          <a href={groupHref} class={`font-bold underline ${covers >= maxCovers ? 'text-on-accent' : 'text-accent'}`}>
            {t['reserver.groupsLink']}
          </a>
        </p>
      </div>

      <fieldset class="flex flex-col gap-3 lg:grid lg:grid-cols-2 lg:items-start lg:gap-4 lg:[&>div:first-of-type]:col-span-2">
        <legend class={legend}>{t['reserver.contact']}</legend>
        <ContactFields t={t} errors={errors} onEdit={(name) => setErrors((e) => without(e, name))} />
      </fieldset>

      <fieldset class="flex flex-col gap-3 lg:grid lg:grid-cols-[minmax(0,3fr)_minmax(0,2fr)] lg:items-start lg:gap-4">
        <legend class={legend}>
          {t['reserver.requests']} <span class="font-normal text-muted">{t['form.optional']}</span>
        </legend>
        <div class="flex flex-wrap gap-2 lg:col-start-1">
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
        <div id="allergy-help" class="flex flex-col gap-1 rounded-theme border-2 border-accent bg-soft p-3.5 lg:col-start-2 lg:row-span-2 lg:row-start-1 lg:gap-2 lg:p-4">
          <span class="flex items-center gap-2 text-[15px] font-bold">
            <svg width="20" height="20" viewBox="0 0 24 24" fill="none" stroke="currentColor" stroke-width="2" stroke-linecap="round" aria-hidden="true" class="shrink-0">
              <circle cx="12" cy="12" r="9" />
              <path d="M12 11v6M12 7.5v.5" />
            </svg>
            {t['reserver.allergy']}
          </span>
          <a href={phone.href} class="inline-flex min-h-11 items-center self-start text-[17px] font-bold text-accent">
            {phone.label}
          </a>
        </div>
        <label class="label lg:col-start-1">
          <span>
            {t['reserver.note']} <span class="text-muted">{t['form.optional']}</span>
          </span>
          <textarea class="field" name="note" rows={3} maxLength={500} placeholder={t['reserver.notePlaceholder']} aria-describedby="allergy-help" />
        </label>
      </fieldset>

      <div class="hp" aria-hidden="true">
        <label>
          {t['form.honeypot']}
          <input type="text" name="website" tabIndex={-1} autocomplete="off" />
        </label>
      </div>

      <div class="flex flex-col gap-2 lg:hidden">
        {errorBox}
        <button type="submit" class="btn-primary" disabled={status === 'sending'}>
          {status === 'sending' ? t['form.sending'] : chosen ? fill(t['reserver.submit']!, { summary }) : t['reserver.submitNoSlot']}
        </button>
        <p class="text-center text-[13px] leading-[18px] text-muted">{t['reserver.confirmInfo']}</p>
      </div>
     </div>

      {/* Desktop: sticky recap with the send button (design/v2 BureauReserver). */}
      <aside class="hidden lg:sticky lg:top-6 lg:flex lg:flex-col lg:gap-3.5 lg:rounded-theme lg:border lg:border-line lg:bg-surface lg:p-6">
        <h2 class="m-0 text-[26px] leading-8">{t['reserver.recapTitle']}</h2>
        <dl class="m-0 grid grid-cols-[auto_minmax(0,1fr)] gap-x-4 gap-y-2.5 text-base">
          <dt class="text-muted">{t['reserver.recapDay']}</dt>
          <dd class="m-0 font-semibold first-letter:uppercase">{day ? formatDay(day, lang, { weekday: 'long', day: 'numeric', month: 'long' }) : '—'}</dd>
          <dt class="text-muted">{t['reserver.recapTime']}</dt>
          <dd class="m-0 font-semibold">{chosen ? hour(chosen, lang) : '—'}</dd>
          <dt class="text-muted">{t['reserver.recapCovers']}</dt>
          <dd class="m-0 font-semibold">{covers}</dd>
          <dt class="text-muted">{t['reserver.recapRequests']}</dt>
          <dd class="m-0">{tags.length ? tags.map((g) => t[`reserver.tag.${g}`]).join(', ') : '—'}</dd>
        </dl>
        {errorBox}
        <button type="submit" class="btn-primary min-h-14 text-lg" disabled={status === 'sending'}>
          {status === 'sending' ? t['form.sending'] : t['reserver.recapSubmit']}
        </button>
        <p class="text-sm leading-5 text-muted">{t['reserver.confirmInfo']}</p>
      </aside>
    </form>
  );
}
