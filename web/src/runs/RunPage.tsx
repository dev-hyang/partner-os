import { useEffect, useRef } from 'react';
import { Link, useParams } from 'react-router';
import { blockedReason } from '../auth/blocked';
import { useSession } from '../auth/session';
import { duration, local, trigger, usd } from './format';
import { RunSources } from './RunSources';
import { RunStatus } from './RunStatus';
import { RunTimeline } from './RunTimeline';
import { useRun } from './useRun';
import { useRunControls } from './useRunControls';

/** One run (PRD S1 §5.4, US-8): totals, per-source counts, the step timeline, and retry, cancel or acknowledge. */
export function RunPage() {
  const { id = '' } = useParams();
  const session = useSession();
  const { detail, error, reload } = useRun(id);
  const controls = useRunControls(() => void reload());
  const blocked = blockedReason(session, 'scans.run');
  const noteRef = useRef<HTMLParagraphElement>(null);
  // A control can remove its own button (Acknowledge, Retry): keep keyboard focus on the result instead of the page body.
  useEffect(() => { if (controls.note) noteRef.current?.focus(); }, [controls.note]);
  if (error) return <main id="main" tabIndex={-1}><p><Link to="/runs">← Run log</Link></p><h1>Run</h1><p role="alert" className="error">{error}</p></main>;
  if (!detail) return <main id="main" tabIndex={-1}><p role="status">Loading…</p></main>;
  const { run } = detail;
  const off = controls.busy || blocked !== null;
  const described = blocked ? 'run-blocked' : undefined;

  return (
    <main id="main" tabIndex={-1}>
      <p><Link to="/runs">← Run log</Link></p>
      <h1>Run {local(run.startedAt)} <RunStatus status={run.status} /></h1>
      <dl className="facts">
        <dt>Trigger</dt><dd>{trigger(run)}</dd>
        <dt>Duration</dt><dd>{duration(run.startedAt, run.endedAt)}</dd>
        <dt>Tokens · cost</dt><dd>{run.tokens} · {usd(run.costUsd)}</dd>
        {run.reason && <><dt>Note</dt><dd>{run.reason}</dd></>}
        {run.retryOf && <><dt>Retry of</dt><dd><Link to={`/runs/${run.retryOf}`}>earlier run</Link></dd></>}
        {detail.scheduleRevision !== null && detail.scheduleRevision !== undefined && (
          <><dt>Schedules</dt><dd><Link to={`/settings/schedules?revision=${detail.scheduleRevision}`}>settings at revision {detail.scheduleRevision}</Link></dd></>
        )}
        {run.acknowledgedAt && <><dt>Acknowledged</dt><dd>{local(run.acknowledgedAt)}</dd></>}
      </dl>
      {blocked && <p className="muted" id="run-blocked">Run controls unavailable: {blocked}.</p>}
      <div className="row">
        {detail.canRetry && <button type="button" disabled={off} aria-describedby={described} onClick={() => void controls.run(run.id, 'retry')}>Retry</button>}
        {detail.canCancel && <button type="button" className="secondary" disabled={off} aria-describedby={described} onClick={() => void controls.run(run.id, 'cancel')}>Cancel run</button>}
        {run.needsAcknowledgement && <button type="button" className="secondary" disabled={off} aria-describedby={described} onClick={() => void controls.run(run.id, 'acknowledge')}>Acknowledge</button>}
      </div>
      {controls.note && <p ref={noteRef} tabIndex={-1} role={controls.note.error ? 'alert' : 'status'} className={controls.note.error ? 'error' : 'notice'}>{controls.note.text}</p>}
      <RunSources sources={detail.sources} />
      <RunTimeline events={detail.events} />
    </main>
  );
}
