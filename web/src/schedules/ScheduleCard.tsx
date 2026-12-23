import { Link } from 'react-router';
import type { Schedule } from '../api/scheduling';
import { inZone, local } from '../runs/format';
import { RunStatus } from '../runs/RunStatus';

interface Props {
  schedule: Schedule;
  /** Why the user may not edit (for example "Requires Maintainer"); null when they may. */
  blocked: string | null;
  onEdit: () => void;
}

/** One schedule: when it fires next, in its own time zone, and how its last run went (US-7). */
export function ScheduleCard({ schedule, blocked, onEdit }: Props) {
  return (
    <li className="queue-row">
      <article aria-labelledby={`schedule-${schedule.id}`}>
        <h3 id={`schedule-${schedule.id}`} className="row-title">{schedule.name}</h3>
        <ul className="badges">
          <li className={`badge ${schedule.enabled ? 'ok' : 'warn'}`}>{schedule.enabled ? '● enabled' : '❚❚ disabled'}</li>
          <li className="badge"><code>{schedule.cron}</code></li>
          <li className="badge">{schedule.timeZone}</li>
        </ul>
        <dl className="facts">
          <dt>Sources</dt><dd>{schedule.sources.length ? schedule.sources.join(', ') : 'all'}</dd>
          <dt>Next fires</dt>
          <dd>{schedule.nextFires.length ? schedule.nextFires.map((f) => inZone(f, schedule.timeZone)).join(' · ') : schedule.enabled ? 'none while all are paused' : 'none while disabled'}</dd>
          <dt>Last run</dt>
          <dd>
            {schedule.lastRun
              ? <><RunStatus status={schedule.lastRun.status} /> <Link to={`/runs/${schedule.lastRun.id}`}>{local(schedule.lastRun.startedAt)}</Link></>
              : 'not yet'}
          </dd>
          <dt>Look-back</dt><dd>{schedule.lookBackMinutes} min · catch-up {schedule.catchUpMinutes} min</dd>
        </dl>
        <button type="button" className="secondary" disabled={blocked !== null} onClick={onEdit}
          aria-describedby={blocked ? 'schedules-blocked' : undefined}>Edit</button>
      </article>
    </li>
  );
}
