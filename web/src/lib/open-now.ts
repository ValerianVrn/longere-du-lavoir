/** Open-now badge text (F14), computed in the browser in Europe/Paris. Times are "HH:MM", days index 0 = Monday. */

export type HoursData = {
  days: { from: string; to: string }[][];
  closed: string[];
  /** Weekday names in the page language, Monday first. */
  names: string[];
  text: { open: string; opensAt: string; tomorrow: string; day: string; closed: string };
};

const weekdays = ['Monday', 'Tuesday', 'Wednesday', 'Thursday', 'Friday', 'Saturday', 'Sunday'];

export function parisParts(now: Date): { date: string; day: number; time: string } {
  const parts = Object.fromEntries(
    new Intl.DateTimeFormat('en-GB', {
      timeZone: 'Europe/Paris',
      weekday: 'long',
      year: 'numeric',
      month: '2-digit',
      day: '2-digit',
      hour: '2-digit',
      minute: '2-digit',
      hourCycle: 'h23',
    })
      .formatToParts(now)
      .map((p) => [p.type, p.value]),
  );
  return { date: `${parts.year}-${parts.month}-${parts.day}`, day: weekdays.indexOf(parts.weekday ?? ''), time: `${parts.hour}:${parts.minute}` };
}

function addDays(date: string, n: number): string {
  const d = new Date(`${date}T12:00:00Z`);
  d.setUTCDate(d.getUTCDate() + n);
  return d.toISOString().slice(0, 10);
}

export function badgeText(data: HoursData, now: Date): string {
  const { date, day, time } = parisParts(now);
  const services = data.closed.includes(date) ? [] : (data.days[day] ?? []);
  if (services.length === 0) return data.text.closed;
  const current = services.find((s) => s.from <= time && time < s.to);
  if (current) return data.text.open.replace('{h}', current.to);
  const later = services.find((s) => time < s.from);
  if (later) return data.text.opensAt.replace('{h}', later.from);
  // Done for today: next opening within a week.
  for (let i = 1; i <= 7; i++) {
    const d = addDays(date, i);
    const first = data.closed.includes(d) ? undefined : data.days[(day + i) % 7]?.[0];
    if (first) {
      return i === 1 ? data.text.tomorrow.replace('{h}', first.from) : data.text.day.replace('{day}', data.names[(day + i) % 7] ?? '').replace('{h}', first.from);
    }
  }
  return data.text.closed;
}
