import type { ComponentChildren } from 'preact';

/**
 * Required fields and inline errors shared by the booking forms (F6/F9).
 * The rules mirror api/Services/Validation.cs; the server stays the authority.
 */

type Strings = Record<string, string>;
export type Errors = Record<string, string>;

const PHONE = /^\+?[0-9 .\-()]{6,30}$/;
const EMAIL = /^[^\s@]+@[^\s@]+\.[^\s@]+$/;

/** Errors for the name, phone and email fields, in the order of the form. */
export function contactErrors(data: FormData, t: Strings): Errors {
  const errors: Errors = {};
  const nom = String(data.get('nom') ?? '').trim();
  const telephone = String(data.get('telephone') ?? '').trim();
  const email = String(data.get('email') ?? '').trim();
  if (!nom) errors.nom = t['form.errName']!;
  if (!telephone) errors.telephone = t['form.errPhone']!;
  else if (!PHONE.test(telephone)) errors.telephone = t['form.errPhoneInvalid']!;
  if (!email) errors.email = t['form.errEmail']!;
  else if (!EMAIL.test(email)) errors.email = t['form.errEmailInvalid']!;
  return errors;
}

/** Field errors of a 400 answer (ValidationProblemDetails), mapped to our messages for the contact fields. */
export async function serverErrors(res: Response, t: Strings): Promise<Errors> {
  try {
    const body = (await res.json()) as { errors?: Record<string, string[]> };
    const keys = Object.keys(body.errors ?? {});
    const errors: Errors = {};
    if (keys.includes('nom')) errors.nom = t['form.errName']!;
    if (keys.includes('telephone')) errors.telephone = t['form.errPhoneInvalid']!;
    if (keys.includes('email')) errors.email = t['form.errEmailInvalid']!;
    return errors;
  } catch {
    return {};
  }
}

/**
 * Moves focus to the first field in error, in `order`. A field is found by its `name`, or by
 * `data-field` for a group (focus goes to its first enabled button or select).
 */
export function focusFirst(form: HTMLFormElement, errors: Errors, order: string[]) {
  const first = order.find((k) => errors[k]);
  if (!first) return;
  const target =
    form.querySelector<HTMLElement>(`[name="${first}"]`) ??
    form.querySelector<HTMLElement>(`[data-field="${first}"] :is(button, select):not([disabled])`) ??
    form.querySelector<HTMLElement>(`[id$="err-${first}"]`);
  target?.focus();
}

export function Required({ t }: { t: Strings }) {
  return <p class="text-sm font-semibold">{t['form.requiredFields']}</p>;
}

/** The star after a required field's label: the input's `required` already tells screen readers. */
export function Star() {
  return <span aria-hidden="true"> *</span>;
}

export function FieldError({ name, text, prefix = '' }: { name: string; text?: string | undefined; prefix?: string }) {
  if (!text) return null;
  return (
    <span id={`${prefix}err-${name}`} tabIndex={-1} class="flex items-start gap-1.5 text-sm leading-5 font-semibold text-error">
      <svg width="18" height="18" viewBox="0 0 24 24" fill="none" stroke="currentColor" stroke-width="2" stroke-linecap="round" aria-hidden="true" class="mt-px shrink-0">
        <circle cx="12" cy="12" r="9" />
        <path d="M12 7v6M12 16.5v.5" />
      </svg>
      {text}
    </span>
  );
}

/** aria attributes of a field or group in error. */
export function invalid(errors: Errors, name: string, prefix = '') {
  return errors[name] ? { 'aria-invalid': true as const, 'aria-describedby': `${prefix}err-${name}` } : {};
}

interface ContactProps {
  t: Strings;
  errors: Errors;
  /** Clears a field's error as soon as the visitor edits it. */
  onEdit: (name: string) => void;
  /** Unique id prefix when several forms share a page (event cards). */
  prefix?: string;
  emailLabel?: string;
  children?: ComponentChildren;
}

/** Name, phone and email: required, with their inline errors. */
export function ContactFields({ t, errors, onEdit, prefix = '', emailLabel }: ContactProps) {
  const field = (name: string) => `field ${errors[name] ? 'border-2 border-error' : ''}`;
  const input = (name: string) => () => onEdit(name);
  return (
    <>
      <div class="label">
        <label for={`${prefix}nom`}>
          {t['form.name']}
          <Star />
        </label>
        <input id={`${prefix}nom`} class={field('nom')} type="text" name="nom" autocomplete="name" required maxLength={100} placeholder={t['form.placeholderName']} onInput={input('nom')} {...invalid(errors, 'nom', prefix)} />
        <FieldError name="nom" text={errors.nom} prefix={prefix} />
      </div>
      <div class="label">
        <label for={`${prefix}telephone`}>
          {t['form.phone']}
          <Star />
        </label>
        <input id={`${prefix}telephone`} class={field('telephone')} type="tel" name="telephone" autocomplete="tel" required maxLength={30} placeholder={t['form.placeholderPhone']} onInput={input('telephone')} {...invalid(errors, 'telephone', prefix)} />
        <FieldError name="telephone" text={errors.telephone} prefix={prefix} />
      </div>
      <div class="label">
        <label for={`${prefix}email`}>
          {emailLabel ?? t['form.emailConfirm']}
          <Star />
        </label>
        <input id={`${prefix}email`} class={field('email')} type="email" name="email" autocomplete="email" required maxLength={200} placeholder={t['form.placeholderEmail']} onInput={input('email')} {...invalid(errors, 'email', prefix)} />
        <FieldError name="email" text={errors.email} prefix={prefix} />
      </div>
    </>
  );
}

export function without(errors: Errors, name: string): Errors {
  if (!errors[name]) return errors;
  const next = { ...errors };
  delete next[name];
  return next;
}
