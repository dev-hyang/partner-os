import { useState } from 'react';
import { Link, useSearchParams } from 'react-router';
import { StatusBanner, type Status } from '../ui/StatusBanner';
import { VersionHistory } from './VersionHistory';

/** Settings → Schedules (ADR-0020): the history of the schedules, which are edited on their own page. */
export function SchedulesTab() {
  const [status, setStatus] = useState<Status | null>(null);
  const [params] = useSearchParams();
  const asked = params.get('revision');
  const revision = asked !== null && /^\d{1,9}$/.test(asked) ? Number(asked) : undefined;
  return (
    <>
      <StatusBanner status={status} onClose={() => setStatus(null)} />
      <p>Create, edit and pause schedules on the <Link to="/schedules">Schedules page</Link>. Every change is kept here as a version.</p>
      <VersionHistory tab="schedules" onStatus={setStatus} runRevision={revision}
        effect="All schedules are replaced by that version. Schedules added since then are removed; their runs stay in the run log. “Pause all” is not changed. The restore is saved as a new version, so it can be undone." />
    </>
  );
}
