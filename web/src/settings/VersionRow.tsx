import type { SettingsVersion } from '../api/settings';
import { local } from '../runs/format';
import { describe, who } from './describe';

interface Props {
  version: SettingsVersion;
  current: boolean;
  usedByRun: boolean;
  blocked: string | null;
  busy: boolean;
  onRestore: () => void;
}

/** One version: who, when, what changed, and Restore. Names come from people, so everything is plain text. */
export function VersionRow({ version: v, current, usedByRun, blocked, busy, onRestore }: Props) {
  return (
    <li className="queue-row">
      <article aria-labelledby={`version-${v.version}`}>
        <h3 id={`version-${v.version}`} className="row-title">Version {v.version}</h3>
        <ul className="badges">
          {current && <li className="badge ok">current</li>}
          {usedByRun && <li className="badge warn">used by the run</li>}
          {v.restoredFrom !== null && <li className="badge">restored from version {v.restoredFrom}</li>}
        </ul>
        <p className="meta">{who(v.changedBy)} · {local(v.changedAt)}</p>
        {v.changes.length === 0
          ? <p className="meta">No field changed.</p>
          : <ul className="changes">{v.changes.map((c) => <li key={c.path}>{describe(c)}</li>)}</ul>}
        {!current && (
          <button type="button" className="secondary" disabled={blocked !== null || busy} onClick={onRestore}
            aria-label={`Restore version ${v.version}`} aria-describedby={blocked ? 'restore-blocked' : undefined}>Restore</button>
        )}
      </article>
    </li>
  );
}
