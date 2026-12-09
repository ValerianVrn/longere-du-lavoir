import { useEffect, useState } from 'preact/hooks';
import { euros } from '../../lib/format';
import { fill } from '../../lib/fill';
import { ContactFields, Required, Star, contactErrors, focusFirst, serverErrors, without, type Errors } from './form';

type Lang = 'fr' | 'en';
type Strings = Record<string, string>;
type Availability = { id: string; restant: number }[];

interface Props {
  lang: Lang;
  t: Strings;
  event: { id: string; prix: number; places: number };
  demo: boolean;
  cgvHref: string;
}

const MAX_PLACES = 10;

// Every event card on the page shares one request.
let availability: Promise<Availability> | null = null;
function loadAvailability(refresh = false): Promise<Availability> {
  if (!availability || refresh) {
    availability = fetch('/api/disponibilites/evenements').then((r) => (r.ok ? (r.json() as Promise<Availability>) : Promise.reject(new Error(String(r.status)))));
  }
  return availability;
}

export default function EventBooking({ lang, t, event, demo, cgvHref }: Props) {
  const [left, setLeft] = useState<number | null>(null);
  const [open, setOpen] = useState(false);
  const [places, setPlaces] = useState(2);
  const [status, setStatus] = useState<'idle' | 'sending' | 'sent'>('idle');
  const [error, setError] = useState('');
  const [errors, setErrors] = useState<Errors>({});
  const paid = event.prix > 0;
  const formId = `reserver-${event.id}`;

  async function refresh(force = false) {
    try {
      const list = await loadAvailability(force);
      setLeft(list.find((a) => a.id === event.id)?.restant ?? 0);
    } catch {
      setLeft(null);
    }
  }

  useEffect(() => {
    void refresh();
  }, []);

  useEffect(() => {
    if (left !== null && places > left) setPlaces(Math.max(1, left));
  }, [left]);

  async function submit(e: Event) {
    e.preventDefault();
    const form = e.currentTarget as HTMLFormElement;
    const data = new FormData(form);
    const found = contactErrors(data, t);
    setErrors(found);
    if (Object.keys(found).length) {
      focusFirst(form, found, ['nom', 'telephone', 'email']);
      return;
    }
    setStatus('sending');
    setError('');
    try {
      const res = await fetch('/api/reservations/evenements', {
        method: 'POST',
        headers: { 'Content-Type': 'application/json' },
        body: JSON.stringify({
          evenement: event.id,
          places,
          nom: data.get('nom'),
          telephone: data.get('telephone'),
          email: data.get('email'),
          langue: lang,
          website: data.get('website'),
        }),
      });
      if (res.status === 201) {
        const body = (await res.json()) as { url: string | null };
        if (body.url) {
          location.assign(body.url);
          return;
        }
        setStatus('sent');
        void refresh(true);
        return;
      }
      const fields = res.status === 400 ? await serverErrors(res, t) : {};
      if (Object.keys(fields).length) {
        setErrors(fields);
        setStatus('idle');
        focusFirst(form, fields, ['nom', 'telephone', 'email']);
        return;
      }
      setError(res.status === 409 ? t['agenda.error409']! : res.status === 429 ? t['reserver.error429']! : res.status === 502 ? t['panier.error502']! : t['form.error']!);
      if (res.status === 409) void refresh(true);
    } catch {
      setError(t['form.errorNetwork']!);
    }
    setStatus('idle');
  }

  const leftText = left === null ? '' : left === 0 ? t['agenda.complet'] : left === 1 ? t['agenda.restant1'] : fill(t['agenda.restant'], { n: left });

  if (status === 'sent') {
    return (
      <div role="status" class="mt-2 flex flex-col gap-1 rounded-theme bg-soft p-3">
        <span class="font-semibold">{t['agenda.sentTitle']}</span>
        <span class="text-sm">{fill(t['agenda.sentText'], { n: places })}</span>
      </div>
    );
  }

  return (
    <div class="mt-1 flex flex-col gap-3">
      <p class="text-sm font-semibold text-accent" aria-live="polite">
        {leftText}
      </p>
      {!open && left !== 0 && (
        <button type="button" class="btn-outline" aria-expanded={false} aria-controls={formId} onClick={() => setOpen(true)}>
          {t['agenda.reserve']}
        </button>
      )}
      {open && (
        <form id={formId} class="flex flex-col gap-3" onSubmit={submit} noValidate>
          <Required t={t} />
          <div class="flex items-center justify-between">
            <span id={`${formId}-places`} class="text-sm font-semibold">
              {t['agenda.seats']}
              <Star />
            </span>
            <div role="group" aria-labelledby={`${formId}-places`} class="flex items-center gap-1">
              <button
                type="button"
                aria-label={t['agenda.less']}
                disabled={places <= 1}
                onClick={() => setPlaces((n) => Math.max(1, n - 1))}
                class="size-11 cursor-pointer rounded-full border-[1.5px] border-field-line bg-surface text-xl text-ink disabled:opacity-40"
              >
                −
              </button>
              <output aria-live="polite" class="min-w-10 text-center text-lg font-bold">
                {places}
              </output>
              <button
                type="button"
                aria-label={t['agenda.more']}
                disabled={places >= Math.min(MAX_PLACES, left ?? MAX_PLACES)}
                onClick={() => setPlaces((n) => Math.min(MAX_PLACES, n + 1))}
                class="size-11 cursor-pointer rounded-full border-[1.5px] border-field-line bg-surface text-xl text-ink disabled:opacity-40"
              >
                +
              </button>
            </div>
          </div>
          <ContactFields t={t} errors={errors} onEdit={(name) => setErrors((e) => without(e, name))} prefix={`${formId}-`} />
          <div class="hp" aria-hidden="true">
            <label>
              {t['form.honeypot']}
              <input type="text" name="website" tabIndex={-1} autocomplete="off" />
            </label>
          </div>
          {error && (
            <p role="alert" class="rounded-theme border border-line bg-surface p-3 text-sm">
              {error}
            </p>
          )}
          <button type="submit" class="btn-primary" disabled={status === 'sending'}>
            {status === 'sending' ? t['form.sending'] : paid ? fill(t['agenda.submitPaid'], { total: euros(event.prix * places, lang) }) : t['agenda.submitFree']}
          </button>
          <p class="text-center text-[13px] leading-[18px] text-muted">
            {paid ? `${t['agenda.paidInfo']}${demo ? ` ${t['panier.testMode']}` : ''}.` : t['agenda.freeInfo']}
            {paid && (
              <>
                {' '}
                {t['cgv.accept']}{' '}
                <a href={cgvHref} class="font-semibold text-accent underline">
                  {t['cgv.link']}
                </a>
                .
              </>
            )}
          </p>
          <button type="button" class="min-h-11 cursor-pointer text-sm font-semibold text-muted underline" onClick={() => setOpen(false)}>
            {t['agenda.cancel']}
          </button>
        </form>
      )}
    </div>
  );
}
