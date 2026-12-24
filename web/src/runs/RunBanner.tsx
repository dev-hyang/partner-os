import { useCallback, useEffect, useState } from 'react';
import { Link } from 'react-router';
import { api } from '../api/client';
import type { Banner } from '../api/scheduling';
import { blockedReason } from '../auth/blocked';
import { useSession } from '../auth/session';
import { local } from './format';
import { MissedExports } from './MissedExports';
import { useRunControls } from './useRunControls';

/** The queue page's banners: exports that stopped, and failed or partial runs until someone acknowledges them (PRD S1 US-8). */
export function RunBanner() {
  const session = useSession();
  const [banner, setBanner] = useState<Banner | null>(null);
  const reload = useCallback(() => api<Banner>('/runs/banner').then(setBanner, () => setBanner(null)), []);
  useEffect(() => { void reload(); }, [reload]);
  const controls = useRunControls(() => void reload());
  const blocked = blockedReason(session, 'scans.run');
  const latest = banner?.latest;
  const missed = <MissedExports missed={banner?.missedExports ?? []} />;
  if (!latest) return missed;

  return (
    <>
      {missed}
      <div role="alert" className="banner">
        <p>
          <span aria-hidden="true">✕ </span>
          {banner.count === 1 ? 'A scan' : `${banner.count} scans`} did not finish cleanly. Latest: {latest.status} at {local(latest.startedAt)}.{' '}
          <Link to={`/runs/${latest.id}`}>Open the run</Link>
        </p>
        <button type="button" className="secondary" disabled={controls.busy || blocked !== null}
          title={blocked ?? undefined} onClick={() => void controls.run(latest.id, 'acknowledge')}>Acknowledge latest</button>
        {blocked && <span className="meta"> Acknowledge unavailable: {blocked}.</span>}
      </div>
    </>
  );
}
