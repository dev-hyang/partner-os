import type { RunEvent } from '../api/scheduling';
import { local } from './format';

const LEVEL_ICON: Record<string, string> = { info: 'ℹ', warn: '!', error: '✕' };

/** The run's step events (PRD S1 §5.4): time, level as icon and text, step, source and the redacted message. */
export function RunTimeline({ events }: { events: RunEvent[] }) {
  return (
    <section aria-labelledby="timeline-heading">
      <h2 id="timeline-heading">Timeline</h2>
      <ol className="timeline">
        {events.map((e, index) => (
          <li key={`${e.at}-${index}`} className={`level-${e.level}`}>
            <span className="meta">{local(e.at)}</span>{' '}
            <span className="badge"><span aria-hidden="true">{LEVEL_ICON[e.level] ?? '·'} </span>{e.level}</span>{' '}
            <span className="label">{e.step}</span>{e.source && <> · {e.source}</>}
            <div className="event-message">{e.message}</div>
            {e.traceId && <div className="meta">trace <code>{e.traceId}</code></div>}
          </li>
        ))}
      </ol>
    </section>
  );
}
