import { useState } from 'react';
import { Link } from 'react-router';
import type { SourceView } from '../api/settings';
import { blockedReason } from '../auth/blocked';
import { useSession } from '../auth/session';
import { local } from '../runs/format';
import { RunStatus } from '../runs/RunStatus';
import { StatusBanner, type Status } from '../ui/StatusBanner';
import { useSources } from './useSources';
import { VersionHistory } from './VersionHistory';

/** Settings → Sources (PRD S1 §5.6): everyone sees them, a Maintainer turns one on or off. */
export function SourcesTab() {
  const blocked = blockedReason(useSession(), 'settings.edit');
  const { view, error, reload, turn } = useSources();
  const [status, setStatus] = useState<Status | null>(null);
  const [saves, setSaves] = useState(0);
  const [busy, setBusy] = useState(false);

  async function onTurn(source: SourceView) {
    setStatus(null);
    setBusy(true);
    const result = await turn(source.name, !source.enabled);
    setBusy(false);
    setStatus(result);
    setSaves((n) => n + 1);
  }

  return (
    <>
      <StatusBanner status={status} onClose={() => setStatus(null)} />
      <p>Turn a source off to leave it out of every scan. How each source connects is set in this instance’s own configuration and is not shown here.</p>
      {error && <p role="alert" className="error">{error}</p>}
      {!view && !error && <p role="status">Loading…</p>}
      {blocked && <p className="muted" id="sources-blocked">Changing sources unavailable: {blocked}.</p>}
      {view?.sources.length === 0 && <p>This instance has no sources configured.</p>}
      <ul className="queue" aria-label="Sources">
        {view?.sources.map((s) => <SourceRow key={s.name} source={s} blocked={blocked !== null} busy={busy} onTurn={() => void onTurn(s)} />)}
      </ul>
      <VersionHistory tab="sources" changed={saves} onStatus={setStatus} onRestored={() => void reload()}
        effect="Every source goes back to on or off as it was in that version, from the next scan on. The restore is saved as a new version, so it can be undone." />
    </>
  );
}

interface RowProps { source: SourceView; blocked: boolean; busy: boolean; onTurn: () => void }

function SourceRow({ source, blocked, busy, onTurn }: RowProps) {
  const { name, enabled, lastScan } = source;
  return (
    <li className="queue-row">
      <article className="source-row">
        <div>
          <h2 className="row-title">{name}</h2>
          <p className="meta">
            Last scan: {lastScan
              ? <><Link to={`/runs/${lastScan.runId}`}>{local(lastScan.startedAt)}</Link> <RunStatus status={lastScan.status} /></>
              : 'none in the run log'}
          </p>
        </div>
        <button type="button" role="switch" aria-checked={enabled} aria-label={`Scan ${name}`} className="switch"
          disabled={blocked || busy} aria-describedby={blocked ? 'sources-blocked' : undefined} onClick={onTurn}>
          {enabled ? 'On' : 'Off'}
        </button>
      </article>
    </li>
  );
}
