import type { RunSource } from '../api/scheduling';
import { RunStatus } from './RunStatus';

/** Per-source counts, cursors and errors (US-8). Scrolls sideways on a phone; the region takes keyboard focus. */
export function RunSources({ sources }: { sources: RunSource[] }) {
  return (
    <section aria-labelledby="sources-heading">
      <h2 id="sources-heading">Sources</h2>
      <div className="table-wrap" role="region" aria-labelledby="sources-heading" tabIndex={0}>
        <table>
          <thead>
            <tr>
              <th scope="col">Source</th><th scope="col">Status</th><th scope="col">Fetched</th><th scope="col">Filtered</th>
              <th scope="col">New</th><th scope="col">Duplicates</th><th scope="col">Needs human</th><th scope="col">Retries</th>
              <th scope="col">Cursor before → after</th>
            </tr>
          </thead>
          <tbody>
            {sources.map((s) => (
              <tr key={s.source}>
                <th scope="row">{s.source}</th>
                <td><RunStatus status={s.status} />{s.error && <div className="meta">{s.error}</div>}</td>
                <td>{s.fetched}</td><td>{s.filtered}</td><td>{s.new}</td><td>{s.duplicates}</td><td>{s.needsHuman}</td><td>{s.retries}</td>
                <td><code>{s.cursorBefore ?? '—'}</code> → <code>{s.cursorAfter ?? '—'}</code></td>
              </tr>
            ))}
          </tbody>
        </table>
      </div>
    </section>
  );
}
