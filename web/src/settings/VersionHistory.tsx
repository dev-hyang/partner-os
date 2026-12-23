import { useEffect, useRef, useState } from 'react';
import type { SettingsTab } from '../api/settings';
import { blockedReason } from '../auth/blocked';
import { useSession } from '../auth/session';
import type { Status } from '../ui/StatusBanner';
import { useVersions } from './useVersions';
import { VersionRow } from './VersionRow';

interface Props {
  tab: SettingsTab;
  /** What a restore does to this tab, said before the person confirms. */
  effect: string;
  onStatus: (status: Status) => void;
  onRestored?: () => void;
  /** Raise it to reload the history after a save. */
  changed?: number;
  /** The schedule revision of the run the person came from. */
  runRevision?: number;
}

/** A tab's versions, newest first, with a confirmed restore for Owners (US-9, ADR-0010 §3). */
export function VersionHistory({ tab, effect, onStatus, onRestored, changed = 0, runRevision }: Props) {
  const session = useSession();
  const hidden = blockedReason(session, 'settings.edit');
  const blocked = blockedReason(session, 'settings.restore');
  const { versions, error, restore } = useVersions(tab, hidden === null, changed);
  const [asking, setAsking] = useState<number | null>(null);
  const [busy, setBusy] = useState(false);

  async function confirm(version: number) {
    setBusy(true);
    const status = await restore(version);
    setBusy(false);
    setAsking(null);
    onStatus(status);
    onRestored?.();
  }

  return (
    <section aria-labelledby="history-title">
      <h2 id="history-title">History</h2>
      {hidden && <p className="muted">History unavailable: {hidden}.</p>}
      {error && <p role="alert" className="error">{error}</p>}
      {!hidden && blocked && <p className="muted" id="restore-blocked">Restore unavailable: {blocked}.</p>}
      {versions?.length === 0 && <p>No versions yet. The first change creates one.</p>}
      {runRevision !== undefined && versions && !versions.some((v) => v.revision === runRevision) && (
        <p className="muted">The run used schedule revision {runRevision}, which is not among the versions listed here.</p>
      )}
      {asking !== null && <ConfirmRestore version={asking} effect={effect} busy={busy} onConfirm={() => void confirm(asking)} onCancel={() => setAsking(null)} />}
      <ul className="queue" aria-label="Versions">
        {versions?.map((v, i) => (
          <VersionRow key={v.version} version={v} current={i === 0} usedByRun={runRevision !== undefined && v.revision === runRevision}
            blocked={blocked} busy={busy} onRestore={() => setAsking(v.version)} />
        ))}
      </ul>
    </section>
  );
}

interface ConfirmProps { version: number; effect: string; busy: boolean; onConfirm: () => void; onCancel: () => void }

function ConfirmRestore({ version, effect, busy, onConfirm, onCancel }: ConfirmProps) {
  const heading = useRef<HTMLHeadingElement>(null);
  useEffect(() => heading.current?.focus(), [version]);
  return (
    <div role="group" aria-labelledby="restore-title" className="action-form">
      <h3 id="restore-title" ref={heading} tabIndex={-1}>Restore version {version}?</h3>
      <p>{effect}</p>
      <div className="row">
        <button type="button" disabled={busy} onClick={onConfirm}>{busy ? 'Restoring…' : `Restore version ${version}`}</button>
        <button type="button" className="secondary" disabled={busy} onClick={onCancel}>Cancel</button>
      </div>
    </div>
  );
}
