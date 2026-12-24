import { Link } from 'react-router';
import type { QueueItem } from '../api/types';
import { Badges } from './Badges';

function when(iso: string): string {
  return new Date(iso).toLocaleString(undefined, { dateStyle: 'medium', timeStyle: 'short' });
}

/** Title and summary are rendered as text: React escapes them, and nothing here builds markup from them. */
export function QueueRow({ item }: { item: QueueItem }) {
  return (
    <li className="queue-row">
      <article aria-labelledby={`title-${item.id}`}>
        <h2 id={`title-${item.id}`} className="row-title">
          <Link to={`/candidates/${item.id}`}>{item.title ?? 'Untitled signal'}</Link>
        </h2>
        <Badges item={item} />
        {item.summary && <p className="summary"><span className="sr-only">Model summary: </span>{item.summary}</p>}
        <p className="meta">
          {item.signals} signal{item.signals === 1 ? '' : 's'} · {item.sources.join(', ') || 'unknown source'}
          {item.confidence !== null && <> · confidence {item.confidence.toFixed(2)}</>}
          {' · '}newest message <time dateTime={item.latestMessageAt}>{when(item.latestMessageAt)}</time>
          {' · '}updated <time dateTime={item.updatedAt}>{when(item.updatedAt)}</time>
        </p>
      </article>
    </li>
  );
}
