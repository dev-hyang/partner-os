// The schedule presets of PRD S1 §5.4. A preset only fills in the cron expression; the server stores cron.

export const PRESETS = [
  { label: 'Every 15 minutes', cron: '*/15 * * * *' },
  { label: 'Hourly', cron: '0 * * * *' },
  { label: 'Weekdays 08:00', cron: '0 8 * * 1-5' },
] as const;

export function presetOf(cron: string): string {
  return PRESETS.find((p) => p.cron === cron)?.cron ?? 'custom';
}

export function browserTimeZone(): string {
  return Intl.DateTimeFormat().resolvedOptions().timeZone || 'UTC';
}
