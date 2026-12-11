import type { ComponentChildren } from 'preact';
import { useState } from 'preact/hooks';
import { choiceLabel, defaultValue, isPhoto, itemLabel, join, main, unit, withoutUnit, DATE, TIME, type Errors, type Json, type JsonObject, type Schema } from '../../lib/contentEditor';

/**
 * Form generated from a collection's JSON Schema (backlog J3): one component per kind of field, French only,
 * 48 px targets, mobile first. `_fr`/`_en` pairs sit side by side from `lg`, stacked below.
 */

export interface FormContext {
  errors: Errors;
  /** "/images/<file>" → thumbnail URL (built site) or data: URL (uploaded in this session). */
  thumbs: Record<string, string>;
  /** Resizes and uploads a photo; returns its content path, or null (the message is shown by the editor). */
  upload: (file: File, path: string) => Promise<string | null>;
  uploading: string | null;
  /** Drops the errors shown for a field once it is changed. */
  clear: (path: string) => void;
}

interface FieldProps {
  schema: Schema;
  value: Json | undefined;
  path: string;
  onChange: (value: Json) => void;
  ctx: FormContext;
  /** Label shown instead of the schema's title (array items). */
  label?: string;
}

export const fieldId = (path: string) => `f-${path.replace(/[^a-zA-Z0-9_-]/g, '-')}`;
const errorId = (path: string) => `${fieldId(path)}-err`;

export function FieldErrors({ path, errors }: { path: string; errors: Errors }) {
  const list = errors[path];
  if (!list?.length) return null;
  return (
    <span id={errorId(path)} class="flex items-start gap-1.5 text-sm leading-5 font-semibold text-error">
      <svg width="18" height="18" viewBox="0 0 24 24" fill="none" stroke="currentColor" stroke-width="2" stroke-linecap="round" aria-hidden="true" class="mt-px shrink-0">
        <circle cx="12" cy="12" r="9" />
        <path d="M12 7v6M12 16.5v.5" />
      </svg>
      {list.join(' ')}
    </span>
  );
}

const aria = (path: string, errors: Errors): { 'aria-invalid': boolean; 'aria-describedby'?: string } =>
  errors[path]?.length ? { 'aria-invalid': true, 'aria-describedby': errorId(path) } : { 'aria-invalid': false };

function Help({ text }: { text?: string | undefined }) {
  return text ? <span class="text-sm leading-5 text-muted">{text}</span> : null;
}

/** A row of chips: one choice (`aria-pressed`), or several when `multiple`. */
function Chips({ options, selected, onToggle, labelledBy, path }: { options: { value: Json; label: string }[]; selected: (v: Json) => boolean; onToggle: (v: Json) => void; labelledBy: string; path: string }) {
  return (
    <div role="group" aria-labelledby={labelledBy} id={fieldId(path)} class="flex flex-wrap gap-2">
      {options.map((o) => {
        const on = selected(o.value);
        return (
          <button
            key={String(o.value)}
            type="button"
            aria-pressed={on}
            onClick={() => onToggle(o.value)}
            class={`min-h-12 cursor-pointer rounded-full border-[1.5px] px-4 text-[15px] font-semibold ${on ? 'border-ink bg-ink text-bg' : 'border-field-line bg-surface text-ink'}`}
          >
            {o.label}
          </button>
        );
      })}
    </div>
  );
}

function Labelled({ id, label, help, path, errors, children, group }: { id: string; label: string; help?: string | undefined; path: string; errors: Errors; children: ComponentChildren; group?: boolean }) {
  return group ? (
    <div class="flex flex-col gap-1.5 text-sm">
      <span id={`${id}-label`} class="font-semibold">
        {label}
      </span>
      <Help text={help} />
      {children}
      <FieldErrors path={path} errors={errors} />
    </div>
  ) : (
    <div class="flex flex-col gap-1.5 text-sm">
      <label for={id} class="font-semibold">
        {label}
      </label>
      <Help text={help} />
      {children}
      <FieldErrors path={path} errors={errors} />
    </div>
  );
}

export function Field(field: FieldProps) {
  const s = main(field.schema);
  const props = { ...field, onChange: (x: Json) => { if (field.ctx.errors[field.path]) field.ctx.clear(field.path); field.onChange(x); } };
  if (isPhoto(s)) return <PhotoField {...props} schema={s} />;
  if (s.type === 'object') return <ObjectField {...props} schema={s} />;
  if (s.type === 'array') return <ArrayField {...props} schema={s} />;
  return <ScalarField {...props} schema={s} />;
}

function ScalarField({ schema: s, value, path, onChange, ctx, label }: FieldProps) {
  const id = fieldId(path);
  const title = label ?? s.title ?? path;
  const help = s.description;
  const errors = ctx.errors;

  if (s.enum) {
    const options = s.enum.map((v) => ({ value: v, label: choiceLabel(s, v) }));
    if (options.length <= 5) {
      return (
        <Labelled id={id} label={title} help={help} path={path} errors={errors} group>
          <Chips labelledBy={`${id}-label`} path={path} options={options} selected={(v) => v === value} onToggle={onChange} />
        </Labelled>
      );
    }
    return (
      <Labelled id={id} label={title} help={help} path={path} errors={errors}>
        <select id={id} class="field" value={String(value)} {...aria(path, errors)} onChange={(e) => {
          const raw = (e.currentTarget as HTMLSelectElement).value;
          onChange(s.enum!.find((v) => String(v) === raw) ?? raw);
        }}>
          {options.map((o) => (
            <option key={String(o.value)} value={String(o.value)}>
              {o.label}
            </option>
          ))}
        </select>
      </Labelled>
    );
  }

  if (s.type === 'boolean') {
    return (
      <Labelled id={id} label={title} help={help} path={path} errors={errors} group>
        <Chips labelledBy={`${id}-label`} path={path} options={[{ value: true, label: 'Oui' }, { value: false, label: 'Non' }]} selected={(v) => v === value} onToggle={onChange} />
      </Labelled>
    );
  }

  if (s.type === 'number' || s.type === 'integer') {
    const u = unit(s.title);
    return (
      <Labelled id={id} label={u ? withoutUnit(title) : title} help={help} path={path} errors={errors}>
        <div class="flex items-center gap-2">
          <input
            id={id}
            class="field max-w-40"
            type="text"
            inputMode={s.type === 'integer' ? 'numeric' : 'decimal'}
            value={typeof value === 'number' ? String(value).replace('.', ',') : String(value ?? '')}
            {...aria(path, errors)}
            onChange={(e) => {
              const raw = (e.currentTarget as HTMLInputElement).value.trim().replace(',', '.');
              const n = Number(raw);
              onChange(raw !== '' && Number.isFinite(n) ? n : raw);
            }}
          />
          {u && <span class="text-base font-semibold" aria-hidden="true">{u}</span>}
          {u && <span class="sr-only">en {u === '€' ? 'euros' : u === '%' ? 'pourcentage' : u === 'min' ? 'minutes' : 'heures'}</span>}
        </div>
      </Labelled>
    );
  }

  const text = typeof value === 'string' ? value : '';
  const inputType = s.pattern === TIME ? 'time' : s.pattern === DATE ? 'date' : s.format === 'email' ? 'email' : s.format === 'uri' ? 'url' : 'text';
  const multiline = inputType === 'text' && (s.multiligne || text.length > 80);
  const set = (e: Event) => onChange((e.currentTarget as HTMLInputElement | HTMLTextAreaElement).value);
  return (
    <Labelled id={id} label={title} help={help} path={path} errors={errors}>
      {multiline ? (
        <textarea id={id} class="field" rows={Math.min(10, Math.max(3, Math.ceil(text.length / 60)))} value={text} {...aria(path, errors)} onInput={set} />
      ) : (
        <input id={id} class={`field ${inputType === 'time' || inputType === 'date' ? 'max-w-48' : ''}`} type={inputType as 'text'} value={text} {...aria(path, errors)} onInput={set} />
      )}
    </Labelled>
  );
}

/** Properties in order; a `_fr` field and its `_en` pair share a row on desktop. */
export function Properties({ schema, value, path, onChange, ctx, skip = [] }: FieldProps & { skip?: string[] }) {
  const props = schema.properties ?? {};
  const v = (value ?? {}) as JsonObject;
  const set = (key: string) => (x: Json) => onChange({ ...v, [key]: x });
  const keys = Object.keys(props).filter((k) => !skip.includes(k));
  const rows: string[][] = [];
  for (const key of keys) {
    if (key.endsWith('_en') && keys.includes(key.replace(/_en$/, '_fr'))) continue;
    const pair = key.endsWith('_fr') ? key.replace(/_fr$/, '_en') : null;
    rows.push(pair && keys.includes(pair) ? [key, pair] : [key]);
  }
  return (
    <>
      {rows.map((row) =>
        row.length === 2 ? (
          <div key={row[0]} class="grid gap-4 lg:grid-cols-2">
            {row.map((k) => (
              <Field key={k} schema={props[k]!} value={v[k]} path={join(path, k)} onChange={set(k)} ctx={ctx} />
            ))}
          </div>
        ) : (
          <Field key={row[0]} schema={props[row[0]!]!} value={v[row[0]!]} path={join(path, row[0]!)} onChange={set(row[0]!)} ctx={ctx} />
        ),
      )}
    </>
  );
}

function ObjectField(props: FieldProps) {
  const { schema: s, path, ctx, label } = props;
  return (
    <fieldset id={fieldId(path)} class="m-0 flex min-w-0 flex-col gap-4 rounded-theme border border-line p-4">
      <legend class="px-1 text-base font-semibold">{label ?? s.title}</legend>
      <Help text={s.description} />
      <Properties {...props} />
      <FieldErrors path={path} errors={ctx.errors} />
    </fieldset>
  );
}

function IconButton({ label, onClick, disabled, d }: { label: string; onClick: () => void; disabled?: boolean; d: string }) {
  return (
    <button type="button" aria-label={label} title={label} disabled={disabled} onClick={onClick} class="flex size-12 cursor-pointer items-center justify-center rounded-theme border-[1.5px] border-field-line bg-surface text-ink disabled:cursor-not-allowed disabled:opacity-40">
      <svg width="20" height="20" viewBox="0 0 24 24" fill="none" stroke="currentColor" stroke-width="2" stroke-linecap="round" stroke-linejoin="round" aria-hidden="true">
        <path d={d} />
      </svg>
    </button>
  );
}

const UP = 'M12 19V5M5 12l7-7 7 7';
const DOWN = 'M12 5v14M19 12l-7 7-7-7';
const REMOVE = 'M4 7h16M10 11v6M14 11v6M6 7l1 13h10l1-13M9 7V4h6v3';

/** Lists: add, remove, move up/down; closed lists of values are chips. */
function ArrayField({ schema: s, value, path, onChange, ctx, label }: FieldProps) {
  const items = Array.isArray(value) ? value : [];
  const item = main(s.items ?? {});
  const title = label ?? s.title ?? path;
  const id = fieldId(path);

  if (item.enum) {
    const options = item.enum.map((v) => ({ value: v, label: choiceLabel(item, v) }));
    const toggle = (v: Json) => {
      const next = items.includes(v) ? items.filter((x) => x !== v) : [...items, v];
      onChange(item.enum!.filter((x) => next.includes(x))); // Keep the list's order.
    };
    return (
      <Labelled id={id} label={title} help={s.description} path={path} errors={ctx.errors} group>
        <Chips labelledBy={`${id}-label`} path={path} options={options} selected={(v) => items.includes(v)} onToggle={toggle} />
      </Labelled>
    );
  }

  const fixed = s.minItems !== undefined && s.minItems === s.maxItems;
  const canAdd = !fixed && (s.maxItems === undefined || items.length < s.maxItems);
  const canRemove = !fixed && items.length > (s.minItems ?? 0);
  const move = (i: number, by: number) => {
    const next = [...items];
    [next[i], next[i + by]] = [next[i + by]!, next[i]!];
    onChange(next);
  };
  const set = (i: number) => (x: Json) => onChange(items.map((y, j) => (j === i ? x : y)));
  const objects = item.type === 'object';

  return (
    <section aria-labelledby={`${id}-label`} id={id} class="flex flex-col gap-3">
      <div class="flex flex-col gap-0.5">
        <h3 id={`${id}-label`} class="m-0 font-sans text-base font-semibold">
          {title}
        </h3>
        <Help text={s.description} />
      </div>
      {items.length === 0 && <p class="text-sm text-muted">Aucun pour le moment.</p>}
      <ol class="m-0 flex list-none flex-col gap-3 p-0">
        {items.map((x, i) => {
          const name = itemLabel(item, x, i);
          const tools = (
            <div class="flex shrink-0 gap-2">
              {!fixed && <IconButton label={`Monter ${name}`} d={UP} disabled={i === 0} onClick={() => move(i, -1)} />}
              {!fixed && <IconButton label={`Descendre ${name}`} d={DOWN} disabled={i === items.length - 1} onClick={() => move(i, 1)} />}
              {canRemove && <IconButton label={`Retirer ${name}`} d={REMOVE} onClick={() => onChange(items.filter((_, j) => j !== i))} />}
            </div>
          );
          return objects ? (
            <li key={i} class="flex flex-col gap-3 rounded-theme border border-line bg-surface p-4">
              <div class="flex items-center justify-between gap-2">
                <span class="min-w-0 truncate font-semibold first-letter:uppercase">{name}</span>
                {tools}
              </div>
              {isPhoto(item) ? <PhotoField schema={item} value={x} path={join(path, i)} onChange={set(i)} ctx={ctx} label="Photo" /> : <Properties schema={item} value={x} path={join(path, i)} onChange={set(i)} ctx={ctx} />}
            </li>
          ) : (
            <li key={i} class="flex items-end gap-2">
              <div class="min-w-0 flex-1">
                <Field schema={item} value={x} path={join(path, i)} onChange={set(i)} ctx={ctx} label={`${item.title ?? title} ${i + 1}`} />
              </div>
              {tools}
            </li>
          );
        })}
      </ol>
      {canAdd && (
        <button type="button" class="btn-outline self-start" onClick={() => onChange([...items, defaultValue(item)])}>
          <span aria-hidden="true">+</span> Ajouter <span class="sr-only">({title})</span>
        </button>
      )}
      <FieldErrors path={path} errors={ctx.errors} />
    </section>
  );
}

/** Photo with preview, "Changer la photo" (resized in the browser, then uploaded) and its two descriptions. */
function PhotoField({ schema: s, value, path, onChange, ctx, label }: FieldProps) {
  const v = (value ?? { image: '', alt_fr: '', alt_en: '' }) as JsonObject;
  const image = String(v.image ?? '');
  const id = fieldId(path);
  const [failed, setFailed] = useState(false);
  const thumb = image ? ctx.thumbs[image] : undefined;
  const busy = ctx.uploading === path;
  const required = (s.required ?? []).includes('alt_fr') && s.properties?.alt_fr?.minLength;

  async function choose(e: Event) {
    const input = e.currentTarget as HTMLInputElement;
    const file = input.files?.[0];
    input.value = '';
    if (!file) return;
    setFailed(false);
    const chemin = await ctx.upload(file, path);
    if (chemin) onChange({ ...v, image: chemin });
    else setFailed(true);
  }

  return (
    <fieldset id={id} class="m-0 flex min-w-0 flex-col gap-4 rounded-theme border border-line p-4">
      <legend class="px-1 text-base font-semibold">{label ?? s.title}</legend>
      <Help text={s.description} />
      <div class="flex flex-col gap-3 sm:flex-row sm:items-center">
        {thumb ? (
          <img src={thumb} alt="" class="aspect-[4/3] w-full max-w-60 rounded-theme object-cover" />
        ) : (
          <div class="flex aspect-[4/3] w-full max-w-60 items-center justify-center rounded-theme bg-photo p-3 text-center text-sm text-muted">
            {image ? 'Aperçu après la publication' : 'Pas de photo'}
          </div>
        )}
        <div class="flex flex-col gap-2">
          <label class={`btn-outline ${busy ? 'pointer-events-none opacity-60' : ''}`}>
            <input type="file" accept="image/jpeg,image/png,image/webp" class="sr-only" disabled={busy} onChange={choose} aria-describedby={errorId(join(path, 'image'))} />
            {busy ? 'Envoi de la photo…' : image ? 'Changer la photo' : 'Ajouter une photo'}
          </label>
          {image && !required && (
            <button type="button" class="inline-flex min-h-12 cursor-pointer items-center text-[15px] font-semibold text-accent underline" onClick={() => onChange({ ...v, image: '', alt_fr: '', alt_en: '' })}>
              Retirer la photo
            </button>
          )}
          {failed && <span class="text-sm font-semibold text-error">La photo n'a pas pu être envoyée.</span>}
        </div>
      </div>
      <FieldErrors path={join(path, 'image')} errors={ctx.errors} />
      <Properties schema={s} value={v} path={path} onChange={onChange} ctx={ctx} skip={['image']} />
    </fieldset>
  );
}
