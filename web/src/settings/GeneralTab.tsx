import { useState } from 'react';
import type { GeneralDocument } from '../api/settings';
import { blockedReason } from '../auth/blocked';
import { useSession } from '../auth/session';
import { CHANGED, StatusBanner, type Status } from '../ui/StatusBanner';
import { GeneralForm } from './GeneralForm';
import { useGeneral } from './useGeneral';
import { VersionHistory } from './VersionHistory';

const SAVED: Status = { tone: 'ok', title: 'Saved.', text: 'Audited and kept as a new version. Restore an earlier version below to undo it.' };

/** Settings → General (PRD S1 §5.6): everyone reads it, the Owner changes it. */
export function GeneralTab() {
  const session = useSession();
  const { view, error, reload, save } = useGeneral();
  const [status, setStatus] = useState<Status | null>(null);
  const [saves, setSaves] = useState(0);

  async function onSave(document: GeneralDocument): Promise<string | null> {
    setStatus(null);
    const result = await save(document, view?.version ?? 0);
    if (typeof result === 'object') return result.problem;
    setStatus(result === 'saved' ? SAVED : CHANGED);
    setSaves((n) => n + 1);
    return null;
  }

  return (
    <>
      <StatusBanner status={status} onClose={() => setStatus(null)} />
      {error && <p role="alert" className="error">{error}</p>}
      {!view && !error && <p role="status">Loading…</p>}
      {view && <GeneralForm key={view.version} view={view} blocked={blockedReason(session, 'policy.edit')} onSave={onSave} />}
      <VersionHistory tab="general" changed={saves} onStatus={setStatus} onRestored={() => void reload()}
        effect="Every field on this tab goes back to that version. The restore is saved as a new version, so it can be undone. A shorter retention deletes older run records for good within a day." />
    </>
  );
}
