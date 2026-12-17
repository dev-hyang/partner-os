import { Link, useParams } from 'react-router';
import type { CandidateDetail } from '../api/types';
import { useSession } from '../auth/session';
import { Badges } from '../queue/Badges';
import { allowed } from './actions';
import { ActionBar } from './ActionBar';
import { CorrectForm } from './CorrectForm';
import { RelationsList } from './RelationsList';
import { SignalCard } from './SignalCard';
import { SplitPanel } from './SplitPanel';
import { useActions, type Notice } from './useActions';
import { useCandidate } from './useCandidate';

const ACT = 'queue.act';

function NoticeLine({ notice }: { notice: Notice | null }) {
  return (
    <p role="status" aria-live="polite" className={notice?.tone === 'error' ? 'error' : 'notice'} hidden={notice === null}>
      {notice?.text} {notice?.link && <Link to={notice.link.to}>{notice.link.label}</Link>}
    </p>
  );
}

function Review({ detail }: { detail: CandidateDetail }) {
  const { candidate, cost } = detail;
  const { snoozedUntil, dismissReason, mergedInto } = candidate.review;
  return (
    <p className="meta">
      State <strong>{candidate.state}</strong>
      {candidate.state === 'snoozed' && snoozedUntil && <> until <time dateTime={snoozedUntil}>{new Date(snoozedUntil).toLocaleString()}</time></>}
      {candidate.state === 'dismissed' && dismissReason && <> · reason: {dismissReason}</>}
      {mergedInto && <> · merged into <Link to={`/candidates/${mergedInto}`}>this candidate</Link></>}
      {' · '}{cost.inputTokens + cost.outputTokens} tokens
      {cost.usd !== null && <> · ${cost.usd.toFixed(4)}</>}
    </p>
  );
}

export function CandidatePage() {
  const { id = '' } = useParams();
  const { detail, error, reload } = useCandidate(id);
  const { busy, notice, run } = useActions(id, reload);
  const session = useSession();
  const back = <p><Link to="/">← Back to the queue</Link></p>;

  if (error) {
    return <main id="main" tabIndex={-1}>{back}<h1>Candidate</h1><p role="alert" className="error">{error}</p></main>;
  }
  if (!detail) {
    return <main id="main" tabIndex={-1}>{back}<p role="status">Loading…</p></main>;
  }

  const { candidate, signals, relations, corrections } = detail;
  const blocked = session.can(ACT)
    ? null
    : session.me?.capabilities.find((c) => c.capability === ACT)?.reason ?? 'not allowed';
  return (
    <main id="main" tabIndex={-1}>
      {back}
      <h1>{candidate.title ?? 'Untitled signal'}</h1>
      <Badges item={candidate} />
      {candidate.summary && <p className="summary"><span className="label">Model summary:</span> {candidate.summary}</p>}
      <Review detail={detail} />
      <NoticeLine notice={notice} />
      <ActionBar item={candidate} busy={busy} run={run} blocked={blocked} />
      <section aria-labelledby="signals-heading">
        <h2 id="signals-heading">Signals ({signals.length})</h2>
        {signals.map((signal) => (
          <SignalCard key={signal.id} signal={signal} corrections={corrections.filter((c) => c.signalId === signal.id)} />
        ))}
        {signals.length > 1 && blocked === null && allowed(candidate.state).split && (
          <SplitPanel signals={signals} version={candidate.version} busy={busy} run={run} />
        )}
        {blocked === null && allowed(candidate.state).correct && (
          <CorrectForm signals={signals} version={candidate.version} busy={busy} run={run} />
        )}
      </section>
      <section aria-labelledby="relations-heading">
        <h2 id="relations-heading">Relations and dependencies</h2>
        <RelationsList relations={relations} />
      </section>
    </main>
  );
}
