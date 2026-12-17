// Formatting shared by the schedules and run log pages. Times come from the API in UTC.

/** A fire time in the schedule's own time zone, for example "Fri, Dec 18, 08:00 CST" (US-7). */
export function inZone(iso: string, timeZone: string): string {
  try {
    return new Intl.DateTimeFormat('en-US', {
      timeZone, weekday: 'short', month: 'short', day: 'numeric', hour: '2-digit', minute: '2-digit', hourCycle: 'h23', timeZoneName: 'short',
    }).format(new Date(iso));
  } catch {
    return iso;
  }
}

/** A run time in the viewer's local time. */
export function local(iso: string): string {
  return new Intl.DateTimeFormat('en-US', { month: 'short', day: 'numeric', hour: '2-digit', minute: '2-digit', second: '2-digit', hourCycle: 'h23' })
    .format(new Date(iso));
}

export function duration(startedAt: string, endedAt: string | null): string {
  if (!endedAt) return 'running';
  const seconds = Math.max(0, Math.round((Date.parse(endedAt) - Date.parse(startedAt)) / 1000));
  return seconds < 60 ? `${seconds} s` : `${Math.floor(seconds / 60)} min ${seconds % 60} s`;
}

export function usd(value: number): string {
  return `$${value.toFixed(value > 0 && value < 0.01 ? 4 : 2)}`;
}

/** "schedule: Weekday mornings" or "user" (the audit trail names who). */
export function trigger(run: { trigger: string; scheduleName: string | null }): string {
  if (run.trigger.startsWith('schedule:')) return `schedule: ${run.scheduleName ?? 'deleted schedule'}`;
  return run.trigger;
}
