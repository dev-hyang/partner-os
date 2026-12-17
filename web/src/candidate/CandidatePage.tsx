import { useEffect, useState } from 'react';
import { Link, useParams } from 'react-router';
import { api } from '../api/client';
import type { CandidateDetail } from '../api/types';
import { Badges } from '../queue/Badges';
import { RelationsList } from './RelationsList';
import { SignalCard } from './SignalCard';

interface Loaded {
  id: string | undefined;
  detail: CandidateDetail | null;
  error: string | null;
}

/** State is keyed by the id it was loaded for, so a new id reads as loading without a reset inside the effect. */
function useCandidate(id: string | undefined) {
  const [loaded, setLoaded] = useState<Loaded>({ id: undefined, detail: null, error: null });
  useEffect(() => {
    let live = true;
    api<CandidateDetail>(`/candidates/${encodeURIComponent(id ?? '')}`)
      .then((detail) => live && setLoaded({ id, detail, error: null }))
      .catch((caught: Error) => live && setLoaded({ id, detail: null, error: caught.message }));
    return () => {
      live = false;
    };
  }, [id]);
  return loaded.id === id ? loaded : { detail: null, error: null };
}

export function CandidatePage() {
  const { id } = useParams();
  const { detail, error } = useCandidate(id);
  const back = <p><Link to="/">← Back to the queue</Link></p>;

  if (error) {
    return <main id="main" tabIndex={-1}>{back}<h1>Candidate</h1><p role="alert" className="error">{error}</p></main>;
  }
  if (!detail) {
    return <main id="main" tabIndex={-1}>{back}<p role="status">Loading…</p></main>;
  }

  const { candidate, signals, relations, cost } = detail;
  return (
    <main id="main" tabIndex={-1}>
      {back}
      <h1>{candidate.title ?? 'Untitled signal'}</h1>
      <Badges item={candidate} />
      {candidate.summary && <p className="summary"><span className="label">Model summary:</span> {candidate.summary}</p>}
      <p className="meta">
        State {candidate.state} · {cost.inputTokens + cost.outputTokens} tokens
        {cost.usd !== null && <> · ${cost.usd.toFixed(4)}</>}
      </p>
      <section aria-labelledby="signals-heading">
        <h2 id="signals-heading">Signals ({signals.length})</h2>
        {signals.map((signal) => <SignalCard key={signal.id} signal={signal} />)}
      </section>
      <section aria-labelledby="relations-heading">
        <h2 id="relations-heading">Relations and dependencies</h2>
        <RelationsList relations={relations} />
      </section>
    </main>
  );
}
