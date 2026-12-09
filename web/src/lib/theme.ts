import { themes, type ThemeKey, type ThemeTokens } from '../../site.config';

function vars(t: ThemeTokens): string {
  return [
    `--t-bg:${t.bg}`,
    `--t-surface:${t.surface}`,
    `--t-ink:${t.ink}`,
    `--t-muted:${t.muted}`,
    `--t-accent:${t.accent}`,
    `--t-on-accent:${t.onAccent}`,
    `--t-soft:${t.soft}`,
    `--t-line:${t.line}`,
    `--t-field-line:${t.fieldLine}`,
    `--t-error:${t.error}`,
    `--t-photo:${t.photo}`,
    `--t-head:${t.headFont}`,
    `--t-head-weight:${t.headWeight}`,
    `--t-radius:${t.radius}`,
    `color-scheme:${t.scheme}`,
  ].join(';');
}

/** CSS variables for the default theme on :root, and for each theme under [data-theme]. */
export function themeCss(defaultTheme: ThemeKey): string {
  const rules = [`:root{${vars(themes[defaultTheme])}}`];
  for (const [key, t] of Object.entries(themes)) {
    rules.push(`:root[data-theme="${key}"]{${vars(t)}}`);
  }
  return rules.join('');
}
