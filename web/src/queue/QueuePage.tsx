import { useMemo } from 'react';
import { Link, useSearchParams } from 'react-router';
import type { QueueFilter } from '../api/types';
import { useSession } from '../auth/session';
import { RunBanner } from '../runs/RunBanner';
import { QueueFilters } from './QueueFilters';
import { QueueRow } from './QueueRow';
import { useQueue } from './useQueue';

function readFilter(params: URLSearchParams): QueueFilter {
  const needsHuman = params.get('needsHuman');
  return {
    state: params.get('state') ?? 'open',
    type: params.get('type') ?? '',
    urgency: params.get('urgency') ?? '',
    needsHuman: needsHuman === 'true' || needsHuman === 'false' ? needsHuman : '',
    source: params.get('source') ?? '',
    sort: params.get('sort') === 'newest' ? 'newest' : '',
  };
}

export function QueuePage() {
  const session = useSession();
  const [params, setParams] = useSearchParams();
  const filter = useMemo(() => readFilter(params), [params]);
  const { items, next, loading, error, loadMore } = useQueue(filter);

  function change(nextFilter: QueueFilter) {
    const query = new URLSearchParams();
    Object.entries(nextFilter).forEach(([key, value]) => value && !(key === 'state' && value === 'open') && query.set(key, value));
    setParams(query);
  }

  return (
    <main id="main" tabIndex={-1}>
      <h1>Review queue</h1>
      <RunBanner />
      {session.can('queue.act') && <p><Link to="/batch">Batch accept…</Link></p>}
      <QueueFilters filter={filter} onChange={change} />
      <p className="muted">Urgency is advisory for now: the model often rates it too high. Use Correct on an item when it is wrong.</p>
      <p className="status" role="status" aria-live="polite">
        {loading ? 'Loading…' : `${items.length} shown${next ? ', more available' : ''}`}
      </p>
      {error && <p role="alert" className="error">{error}</p>}
      {!loading && !error && items.length === 0 && <p>Nothing here. Try another filter.</p>}
      <ol className="queue" aria-label={filter.sort === 'newest' ? 'Candidates, newest message first' : 'Candidates, most urgent first'}>
        {items.map((item) => <QueueRow key={item.id} item={item} />)}
      </ol>
      {next && <button type="button" onClick={loadMore} disabled={loading}>Load more</button>}
    </main>
  );
}
