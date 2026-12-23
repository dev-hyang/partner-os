import type { SettingsChange } from '../api/settings';

const isObject = (value: unknown): value is Record<string, unknown> => typeof value === 'object' && value !== null && !Array.isArray(value);

const words = (text: string) => text.replace(/([A-Z])/g, ' $1').toLowerCase();

function show(value: unknown): string {
  if (value === null || value === undefined) return 'not set';
  if (value === '') return 'empty';
  if (Array.isArray(value)) return value.length ? value.map(show).join(value.some(isObject) ? ' | ' : ', ') : 'none';
  if (typeof value === 'boolean') return value ? 'on' : 'off';
  return isObject(value) ? Object.keys(value).sort().map((key) => `${words(key)} ${show(value[key])}`).join('; ') : String(value);
}

/** "schedules[Mornings].cron" → "Mornings: cron"; "workingHours.start" → "working hours: start". */
function label(path: string): string {
  const entry = /^\w+\[(.*)\](?:\.(\w+))?$/.exec(path);
  if (entry) return entry[2] ? `${entry[1]}: ${words(entry[2])}` : entry[1] ?? path;
  return path.split('.').map(words).join(': ');
}

/** The server names a refused field in code ("timeZone: use …"); people read "Time zone: use …". */
export function readable(problem: string): string {
  const [field = '', ...rest] = problem.split(':');
  if (rest.length === 0 || !/^\w+$/.test(field)) return problem;
  return `${field.charAt(0).toUpperCase()}${words(field.slice(1))}:${rest.join(':')}`;
}

/** One changed field in words, for example "Mornings: cron 0 8 * * * → 0 9 * * *". */
export function describe({ path, before, after }: SettingsChange): string {
  if (path.endsWith(']') && before === null) return `${label(path)} added`;
  if (path.endsWith(']') && after === null) return `${label(path)} removed`;
  return before === null ? `${label(path)}: ${show(after)}` : `${label(path)}: ${show(before)} → ${show(after)}`;
}

/** "user:lead" → "lead"; "system" stays. */
export function who(actor: string): string {
  return actor.replace(/^user:/, '');
}
