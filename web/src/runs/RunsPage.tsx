import { Link } from 'react-router';
import type { RunItem } from '../api/scheduling';
import { duration, local, trigger, usd } from './format';
import { RunStatus } from './RunStatus';
import { useRuns } from './useRuns';

function RunRow({ run }: { run: RunItem }) {
  return (
    <li className="queue-row">
      <article aria-labelledby={`run-${run.id}`}>
        <h2 id={`run-${run.id}`} className="row-title">
          <Link to={`/runs/${run.id}`}>{local(run.startedAt)}</Link> <RunStatus status={run.status} />
          {run.needsAcknowledgement && <span className="badge danger">needs acknowledging</span>}
        </h2>
        <p className="meta">
          {trigger(run)} · {run.sources.join(', ') || 'no sources'} · {duration(run.startedAt, run.endedAt)}
          {' · '}{run.tokens} tokens · {usd(run.costUsd)}
          {run.errors > 0 && <> · {run.errors} error{run.errors === 1 ? '' : 's'}</>}
          {run.reason && <> · {run.reason}</>}
        </p>
      </article>
    </li>
  );
}

/** The run log (PRD S1 §5.4, US-8): every scheduled, manual, skipped and missed run, newest first. */
export function RunsPage() {
  const { items, next, loading, error, loadMore, reload } = useRuns();
  return (
    <main id="main" tabIndex={-1}>
      <h1>Run log</h1>
      <p className="row"><Link to="/schedules">Schedules and Scan now</Link>
        <button type="button" className="link" onClick={() => void reload()}>Refresh</button></p>
      <p className="status" role="status" aria-live="polite">{loading ? 'Loading…' : `${items.length} runs shown${next ? ', more available' : ''}`}</p>
      {error && <p role="alert" className="error">{error}</p>}
      {!loading && !error && items.length === 0 && <p>No runs yet. Start one with Scan now.</p>}
      <ol className="queue" aria-label="Runs, newest first">
        {items.map((run) => <RunRow key={run.id} run={run} />)}
      </ol>
      {next && <button type="button" onClick={loadMore} disabled={loading}>Load more</button>}
    </main>
  );
}
