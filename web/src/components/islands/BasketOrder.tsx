import { useEffect, useMemo, useState } from 'preact/hooks';
import { euros, hour, hourRange } from '../../lib/format';
import { fill } from '../../lib/fill';
import { formatDay, parisDateTime } from '../../lib/paris';
import { ContactFields, FieldError, Required, Star, contactErrors, focusFirst, serverErrors, without, type Errors } from './form';

type Lang = 'fr' | 'en';
type Strings = Record<string, string>;

export type Product = {
  id: string;
  /** Demo theme the product belongs to (D1): only the current theme's products are offered. */
  theme: string;
  titre: string;
  prix: number;
  /** Name of the choice (e.g. "Garniture"), shown as the legend of the option chips. */
  choix: string;
  options: { nom: string; supplement: number; epuise: boolean }[];
  delai: number;
  /** Optimised 120 px photo for the desktop lines (I9); null without a photo. */
  photo: { src: string; srcset: string; alt: string } | null;
};
type Line = { produit: string; quantite: number; option: number | null };
type Slot = { heure: string; fin: string; debut: string; restant: number };
type Day = { date: string; creneaux: Slot[] };

interface Props {
  lang: Lang;
  t: Strings;
  products: Product[];
  phone: { href: string; label: string };
  demo: boolean;
  cgvHref: string;
  catalogHref: string;
  defaultTheme: string;
}

const STORAGE_KEY = 'panier';
const MAX_QTY = 9;
const DAYS_SHOWN = 4;

function readCart(): Line[] {
  try {
    const raw = sessionStorage.getItem(STORAGE_KEY);
    return raw ? (JSON.parse(raw) as Line[]) : [];
  } catch {
    return [];
  }
}

function writeCart(lines: Line[]) {
  try {
    sessionStorage.setItem(STORAGE_KEY, JSON.stringify(lines));
  } catch {
    // Private mode: the basket lives as long as the page.
  }
  // The header badge (Header.astro) follows the basket.
  window.dispatchEvent(new CustomEvent('panier:change'));
}

/** First option that is not sold out; null for a product without options. */
function defaultOption(p: Product): number | null {
  if (!p.options.length) return null;
  const free = p.options.findIndex((o) => !o.epuise);
  return free < 0 ? 0 : free;
}

function currentTheme(fallback: string): string {
  return typeof document === 'undefined' ? fallback : (document.documentElement.dataset.theme ?? fallback);
}

export default function BasketOrder({ lang, t, products: allProducts, phone, demo, cgvHref, catalogHref, defaultTheme }: Props) {
  // Demo: the theme switcher also swaps the baskets (D1).
  const [theme, setTheme] = useState(() => currentTheme(defaultTheme));
  useEffect(() => {
    const sync = () => setTheme(currentTheme(defaultTheme));
    sync();
    const observer = new MutationObserver(sync);
    observer.observe(document.documentElement, { attributes: true, attributeFilter: ['data-theme'] });
    return () => observer.disconnect();
  }, [defaultTheme]);
  const products = useMemo(() => allProducts.filter((p) => p.theme === theme), [allProducts, theme]);
  const byId = useMemo(() => new Map(products.map((p) => [p.id, p])), [products]);
  const [lines, setLines] = useState<Line[]>([]);
  // False in the server HTML: the basket lives in this tab's storage, so space is reserved
  // for one line and the "add" select until it is read (no layout shift, Lighthouse CLS).
  const [ready, setReady] = useState(false);
  const [days, setDays] = useState<Day[] | null>(null);
  const [loadError, setLoadError] = useState(false);
  const [day, setDay] = useState<string | null>(null);
  const [slot, setSlot] = useState<string | null>(null);
  const [status, setStatus] = useState<'idle' | 'sending'>('idle');
  const [error, setError] = useState('');
  const [errors, setErrors] = useState<Errors>({});
  const [now, setNow] = useState(() => Date.now());

  // Basket from this tab's session, plus the product picked on the catalogue (?ajout=id).
  useEffect(() => {
    // An option sold out since it was picked falls back to the first one still available.
    let cart = readCart()
      .filter((l) => byId.has(l.produit))
      .map((l) => {
        const p = byId.get(l.produit)!;
        return l.option !== null && p.options[l.option]?.epuise === false ? l : { ...l, option: defaultOption(p) };
      });
    const added = new URLSearchParams(location.search).get('ajout');
    const product = added ? byId.get(added) : undefined;
    if (product) {
      const option = defaultOption(product);
      const existing = cart.find((l) => l.produit === product.id && l.option === option);
      cart = existing
        ? cart.map((l) => (l === existing ? { ...l, quantite: Math.min(MAX_QTY, l.quantite + 1) } : l))
        : [...cart, { produit: product.id, quantite: 1, option }];
      history.replaceState(null, '', location.pathname);
    }
    setLines(cart);
    setReady(true);
  }, [byId]);

  useEffect(() => writeCart(lines), [lines]);

  async function loadSlots() {
    setLoadError(false);
    try {
      const res = await fetch('/api/disponibilites/paniers');
      if (!res.ok) throw new Error(String(res.status));
      setDays(((await res.json()) as { jours: Day[] }).jours);
      setNow(Date.now());
    } catch {
      setLoadError(true);
    }
  }

  useEffect(() => {
    void loadSlots();
  }, []);

  const notice = lines.reduce((h, l) => Math.max(h, byId.get(l.produit)?.delai ?? 0), 0);
  const deadline = (s: Slot) => new Date(s.debut).getTime() - notice * 3600_000;
  const orderable = (s: Slot) => s.restant > 0 && now <= deadline(s);
  const shownDays = (days ?? []).filter((d) => d.creneaux.some(orderable)).slice(0, DAYS_SHOWN);

  // Keep a valid choice: the first orderable slot of the chosen (or first) day.
  useEffect(() => {
    if (!days) return;
    const current = shownDays.find((d) => d.date === day) ?? shownDays[0];
    if (!current) {
      setDay(null);
      setSlot(null);
      return;
    }
    if (current.date !== day) setDay(current.date);
    const chosenSlot = current.creneaux.find((s) => s.heure === slot);
    if (!chosenSlot || !orderable(chosenSlot)) setSlot(current.creneaux.find(orderable)?.heure ?? null);
  }, [days, day, slot, notice, now]);

  const currentDay = shownDays.find((d) => d.date === day);
  const chosen = currentDay?.creneaux.find((s) => s.heure === slot && orderable(s));
  const unit = (l: Line) => {
    const p = byId.get(l.produit)!;
    return p.prix + (l.option === null ? 0 : (p.options[l.option]?.supplement ?? 0));
  };
  const total = lines.reduce((sum, l) => sum + unit(l) * l.quantite, 0);
  const longDay = (d: string) => formatDay(d, lang, { weekday: 'long', day: 'numeric', month: 'long' });

  function deadlineText(s: Slot): string {
    const { date, time } = parisDateTime(new Date(deadline(s)));
    return `${longDay(date)}, ${hour(time, lang)}`;
  }

  function setQty(index: number, quantite: number) {
    setLines((list) => (quantite <= 0 ? list.filter((_, i) => i !== index) : list.map((l, i) => (i === index ? { ...l, quantite: Math.min(MAX_QTY, quantite) } : l))));
  }

  function addProduct(id: string) {
    const product = byId.get(id);
    if (!product) return;
    setLines((list) => [...list, { produit: id, quantite: 1, option: defaultOption(product) }]);
    setErrors((e) => without(e, 'lines'));
  }

  async function submit(event: Event) {
    event.preventDefault();
    const form = event.currentTarget as HTMLFormElement;
    const data = new FormData(form);
    const found: Errors = {
      ...(lines.length ? {} : { lines: t['panier.errEmpty']! }),
      ...(chosen ? {} : { slot: t['panier.errSlot']! }),
      ...contactErrors(data, t),
    };
    setErrors(found);
    if (!chosen || !day || lines.length === 0 || Object.keys(found).length) {
      focusFirst(form, found, ['lines', 'slot', 'nom', 'telephone', 'email']);
      return;
    }
    setStatus('sending');
    setError('');
    try {
      const res = await fetch('/api/commandes/paniers', {
        method: 'POST',
        headers: { 'Content-Type': 'application/json' },
        body: JSON.stringify({
          lignes: lines,
          date: day,
          heure: chosen.heure,
          nom: data.get('nom'),
          telephone: data.get('telephone'),
          email: data.get('email'),
          langue: lang,
          website: data.get('website'),
        }),
      });
      if (res.status === 201) {
        const { url } = (await res.json()) as { url: string };
        writeCart([]);
        location.assign(url);
        return;
      }
      const fields = res.status === 400 ? await serverErrors(res, t) : {};
      if (Object.keys(fields).length) {
        setErrors(fields);
        setStatus('idle');
        focusFirst(form, fields, ['nom', 'telephone', 'email']);
        return;
      }
      setError(res.status === 409 ? t['panier.error409']! : res.status === 429 ? t['reserver.error429']! : res.status === 502 ? t['panier.error502']! : t['form.error']!);
      if (res.status === 409) await loadSlots();
    } catch {
      setError(t['form.errorNetwork']!);
    }
    setStatus('idle');
  }

  const chip = (on: boolean) => (on ? 'border-accent bg-accent text-on-accent' : 'border-field-line bg-surface text-ink');
  const offChip = 'border-line bg-bg text-muted line-through cursor-not-allowed';
  const stepper = 'size-11 cursor-pointer rounded-full border-[1.5px] border-field-line bg-surface text-xl text-ink disabled:opacity-40';
  const notInCart = products.filter((p) => !lines.some((l) => l.produit === p.id));
  const errorBox = error && (
    <p role="alert" class="rounded-theme border border-line bg-surface p-3 text-sm">
      {error}
    </p>
  );
  const payLabel =
    status === 'sending'
      ? t['panier.redirecting']
      : lines.length === 0
        ? t['panier.payEmpty']
        : chosen
          ? fill(t['panier.pay'], { total: euros(total, lang) })
          : t['panier.payNoSlot'];
  const payInfo = (
    <>
      {t['panier.stripeInfo']}
      {demo ? ` ${t['panier.testMode']}` : ''}.{' '}
      {t['cgv.accept']}{' '}
      <a href={cgvHref} class="font-semibold text-accent underline">
        {t['cgv.link']}
      </a>
      .
    </>
  );

  return (
    <div class="lg:mx-auto lg:grid lg:max-w-[1200px] lg:grid-cols-[minmax(0,7fr)_minmax(0,4fr)] lg:items-start lg:gap-14 lg:px-10 lg:pt-10">
    <form id="basket-form" class="flex flex-col gap-[22px] px-5 pt-[18px] pb-7 lg:gap-8 lg:p-0" onSubmit={submit} noValidate>
      <div class="flex flex-col gap-1 lg:gap-1.5">
        <h1 class="m-0 text-[28px] leading-[34px] lg:text-[44px] lg:leading-[50px]">{t['panier.title']}</h1>
        {!loadError && <p class="min-h-10 text-sm leading-5 text-muted lg:min-h-6 lg:text-base lg:leading-6">{chosen && fill(t['panier.deadline'], { date: deadlineText(chosen) })}</p>}
        <Required t={t} />
      </div>

      <section
        class={`flex flex-col gap-3 lg:gap-3.5 ${ready ? '' : 'min-h-[386px] [[data-cart=empty]_&]:min-h-[195px]'}`}
        aria-label={t['panier.title']}
        aria-describedby={errors.lines ? 'err-lines' : undefined}
        data-field="lines"
      >
        {ready && lines.length === 0 && (
          <div class="flex flex-col items-start gap-2 rounded-theme border border-line bg-surface p-4">
            <p class="text-[15px]">{t['panier.empty']}</p>
            <a href={catalogHref} class="inline-flex min-h-11 items-center font-semibold text-accent underline">
              {t['panier.catalog']}
            </a>
          </div>
        )}
        {lines.map((l, i) => {
          const p = byId.get(l.produit)!;
          return (
            <div
              key={`${l.produit}-${i}`}
              class={`rounded-theme border border-line bg-surface p-3.5 lg:p-[18px] ${p.photo ? 'lg:grid lg:grid-cols-[120px_minmax(0,1fr)] lg:items-start lg:gap-5' : ''}`}
            >
              {p.photo && (
                <img src={p.photo.src} srcset={p.photo.srcset} alt={p.photo.alt} width={120} height={120} loading="lazy" decoding="async" class="hidden size-[120px] rounded-theme object-cover lg:block" />
              )}
              <div class="flex flex-col gap-2.5 lg:gap-3">
              <div class="flex items-baseline justify-between gap-2 lg:gap-4 lg:text-lg">
                <span class="font-semibold">{p.titre}</span>
                <span class="font-semibold whitespace-nowrap lg:font-bold">{euros(unit(l) * l.quantite, lang)}</span>
              </div>
              {p.options.length > 0 && (
                <fieldset class="flex flex-col">
                  <legend class="mb-1.5 text-[13px] font-semibold lg:mb-2 lg:text-sm">
                    {p.choix}
                    <Star />
                  </legend>
                  <div class="flex flex-wrap gap-1.5 lg:gap-2">
                    {p.options.map((o, j) => {
                      const label = `${o.nom}${o.supplement ? ` (+${euros(o.supplement, lang)})` : ''}`;
                      const on = !o.epuise && l.option === j;
                      return (
                        <button
                          type="button"
                          key={j}
                          disabled={o.epuise}
                          aria-pressed={on}
                          aria-label={o.epuise ? fill(t['panier.soldOutAria'], { option: label }) : undefined}
                          onClick={() => setLines((list) => list.map((x, k) => (k === i ? { ...x, option: j } : x)))}
                          class={`min-h-12 cursor-pointer rounded-full border-[1.5px] px-3.5 text-sm font-semibold lg:px-4 ${o.epuise ? offChip : chip(on)}`}
                        >
                          {label}
                          {o.epuise ? ` · ${t['panier.soldOut']}` : ''}
                        </button>
                      );
                    })}
                  </div>
                </fieldset>
              )}
              <div role="group" aria-label={fill(t['panier.qty'], { nom: p.titre })} class="flex items-center gap-1 self-end">
                <button type="button" class={stepper} aria-label={fill(t['panier.less'], { nom: p.titre })} onClick={() => setQty(i, l.quantite - 1)}>
                  −
                </button>
                <output aria-live="polite" class="min-w-10 text-center text-lg font-bold">
                  {l.quantite}
                </output>
                <button type="button" class={stepper} aria-label={fill(t['panier.more'], { nom: p.titre })} disabled={l.quantite >= MAX_QTY} onClick={() => setQty(i, l.quantite + 1)}>
                  +
                </button>
              </div>
              </div>
            </div>
          );
        })}
        {notInCart.length > 0 && (
          <label class="label text-sm lg:max-w-[420px]">
            {t['panier.add']}
            <select
              class="field"
              value=""
              onChange={(e) => {
                addProduct((e.currentTarget as HTMLSelectElement).value);
                (e.currentTarget as HTMLSelectElement).value = '';
              }}
            >
              <option value="">{t['panier.addChoose']}</option>
              {notInCart.map((p) => (
                <option key={p.id} value={p.id}>
                  {p.titre} · {euros(p.prix, lang)}
                </option>
              ))}
            </select>
          </label>
        )}
        <FieldError name="lines" text={errors.lines} />
      </section>

      <div
        class={`flex flex-col gap-4 lg:grid lg:grid-cols-[minmax(0,2fr)_minmax(0,3fr)] lg:items-start lg:gap-5 lg:[&>p]:col-span-2 ${!loadError && (!days || (shownDays.length > 0 && !currentDay)) ? 'min-h-[357px] lg:min-h-0' : ''}`}
        aria-busy={!days && !loadError}>
        {loadError && <p class="text-sm text-muted">{t['panier.loadError']}</p>}
        {!days && !loadError && <p class="text-sm text-muted">{t['panier.loading']}</p>}
        {days && shownDays.length === 0 && (
          <p class="text-sm text-muted">
            {t['panier.noSlot']}{' '}
            <a href={phone.href} class="font-semibold text-accent">
              {phone.label}
            </a>
          </p>
        )}
        {shownDays.length > 0 && (
          <fieldset class="flex flex-col gap-2 rounded-theme border border-line bg-surface px-3.5 pt-1 pb-3.5 lg:px-[18px] lg:pb-[18px]">
            <legend class="px-1.5 text-base font-bold lg:text-[17px]">
              {t['panier.pickupDay']}
              <Star />
            </legend>
            <div class="grid grid-cols-2 gap-2 lg:grid-cols-1">
              {shownDays.map((d) => (
                <button
                  type="button"
                  key={d.date}
                  aria-pressed={d.date === day}
                  onClick={() => {
                    setDay(d.date);
                    setSlot(null);
                  }}
                  class={`min-h-12 cursor-pointer rounded-theme border-[1.5px] text-[15px] font-semibold first-letter:uppercase lg:min-h-[52px] lg:text-base ${chip(d.date === day)}`}
                >
                  {formatDay(d.date, lang, { weekday: 'short', day: 'numeric', month: 'short' })}
                </button>
              ))}
            </div>
          </fieldset>
        )}
        {currentDay && (
          <fieldset
            class="flex flex-col gap-2 rounded-theme border border-line bg-surface px-3.5 pt-1 pb-3.5 lg:col-start-2 lg:row-start-1 lg:px-[18px] lg:pb-[18px]"
            aria-describedby={errors.slot ? 'err-slot' : undefined}
            data-field="slot"
          >
            <legend class="px-1.5 text-base font-bold lg:text-[17px]">
              {t['panier.pickupTime']}
              <Star />
            </legend>
            <div class="grid grid-cols-2 gap-2">
              {currentDay.creneaux.map((s) => {
                const label = hourRange(s.heure, s.fin, lang);
                const full = s.restant === 0;
                const disabled = !orderable(s);
                return (
                  <button
                    type="button"
                    key={s.heure}
                    disabled={disabled}
                    aria-pressed={!disabled && s.heure === slot}
                    aria-label={full ? fill(t['panier.fullAria'], { h: label }) : disabled ? fill(t['panier.lateAria'], { h: label }) : label}
                    onClick={() => {
                      setSlot(s.heure);
                      setErrors((e) => without(e, 'slot'));
                    }}
                    class={`min-h-12 cursor-pointer rounded-theme border-[1.5px] text-[15px] font-semibold ${disabled ? offChip : chip(s.heure === slot)}`}
                  >
                    {label}
                  </button>
                );
              })}
            </div>
            <span class="text-[13px] text-muted">{t['panier.fullLegend']}</span>
          </fieldset>
        )}
        <div class="contents lg:col-span-2 lg:block lg:empty:hidden">
          <FieldError name="slot" text={errors.slot} />
        </div>
      </div>

      <fieldset class="flex flex-col gap-3 lg:grid lg:grid-cols-2 lg:items-start lg:gap-4 lg:[&>div:first-of-type]:col-span-2">
        <legend class="mb-2 text-sm font-semibold lg:mb-2.5 lg:text-[17px] lg:font-bold">{t['panier.contact']}</legend>
        <ContactFields t={t} errors={errors} onEdit={(name) => setErrors((e) => without(e, name))} />
      </fieldset>

      <div class="hp" aria-hidden="true">
        <label>
          {t['form.honeypot']}
          <input type="text" name="website" tabIndex={-1} autocomplete="off" />
        </label>
      </div>

      <div class="flex flex-col gap-2 lg:hidden">
        <div class="flex items-baseline justify-between text-lg font-bold">
          <span>{t['panier.total']}</span>
          <span>{euros(total, lang)}</span>
        </div>
        {errorBox}
        <button type="submit" class="btn-primary" disabled={status === 'sending'}>
          {payLabel}
        </button>
        <p class="text-center text-[13px] leading-[18px] text-muted">
          {chosen && day ? fill(t['panier.pickupSummary'], { day: longDay(day), range: hourRange(chosen.heure, chosen.fin, lang) }) : t['panier.payNoSlot']} ·{' '}
          {payInfo}
        </p>
      </div>
    </form>

    {/* Desktop: sticky summary with the pay button (design/v2 BureauPanier). */}
    <aside class="hidden lg:sticky lg:top-6 lg:flex lg:flex-col lg:gap-3.5 lg:rounded-theme lg:border lg:border-line lg:bg-surface lg:p-6">
      <h2 class="m-0 text-[26px] leading-8">{t['panier.recapTitle']}</h2>
      {lines.length === 0 && <p class="text-muted">{t['panier.empty']}</p>}
      {lines.map((l, i) => {
        const p = byId.get(l.produit)!;
        return (
          <div key={`r-${l.produit}-${i}`} class="flex justify-between gap-3">
            <span class="text-muted">
              {l.quantite} × {p.titre}
            </span>
            <span class="whitespace-nowrap">{euros(unit(l) * l.quantite, lang)}</span>
          </div>
        );
      })}
      <div class="flex flex-col gap-0.5 border-y border-line py-3">
        <span class="text-sm text-muted">{t['panier.recapPickup']}</span>
        <span class="font-semibold first-letter:uppercase">
          {chosen && day ? `${longDay(day)}, ${hourRange(chosen.heure, chosen.fin, lang)}` : t['panier.payNoSlot']}
        </span>
      </div>
      <div class="flex items-baseline justify-between">
        <span class="font-semibold">{t['panier.total']}</span>
        <span class="text-[26px] font-bold">{euros(total, lang)}</span>
      </div>
      {errorBox}
      <button type="submit" form="basket-form" class="btn-primary min-h-14 text-lg" disabled={status === 'sending'}>
        {payLabel}
      </button>
      <p class="text-sm leading-5 text-muted first-letter:uppercase">{payInfo}</p>
    </aside>
    </div>
  );
}
