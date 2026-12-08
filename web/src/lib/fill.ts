/** Replaces {name} placeholders in a UI string (islands get their strings as props). */
export function fill(text: string | undefined, params: Record<string, string | number>): string {
  return Object.entries(params).reduce((s, [k, v]) => s.replaceAll(`{${k}}`, String(v)), text ?? '');
}
