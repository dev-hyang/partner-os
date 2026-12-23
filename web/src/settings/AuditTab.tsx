import type { AuditItem, SettingsChange } from '../api/settings';
import { local } from '../runs/format';
import { describe, who } from './describe';
import { useAudit } from './useAudit';

const DECISION = { allow: ['allowed', 'badge ok'], deny: ['refused', 'badge danger'], needs_approval: ['needs approval', 'badge warn'] } as const;

function changes({ before, after }: AuditItem): SettingsChange[] {
  const paths = [...new Set([...Object.keys(before ?? {}), ...Object.keys(after ?? {})])];
  return paths.map((path) => ({ path, before: before?.[path] ?? null, after: after?.[path] ?? null }));
}

/** One row. Values are the stored ones, as plain text: a redaction token appears as the token (CR-011). */
function AuditRow({ item }: { item: AuditItem }) {
  const [label, style] = DECISION[item.decision];
  const changed = changes(item);
  return (
    <li className="queue-row">
      <article aria-labelledby={`audit-${item.id}`}>
        <h2 id={`audit-${item.id}`} className="row-title">{item.action} <span className={style}>{label}</span></h2>
        <p className="meta">{who(item.actor)} · {local(item.at)} · {item.target}</p>
        {changed.length > 0 && <ul className="changes">{changed.map((c) => <li key={c.path}>{describe(c)}</li>)}</ul>}
      </article>
    </li>
  );
}

/** Settings → Audit: who did what, newest first. The server decides whose rows are in it. */
export function AuditTab() {
  const { items, scope, next, loading, error, loadMore } = useAudit();
  return (
    <>
      {scope === 'own' && <p>You see your own actions. A Maintainer or the Owner sees everyone’s, and refused calls.</p>}
      {scope === 'all' && <p>Everyone’s actions, the system’s own, and refused calls. Rows cannot be changed.</p>}
      <p className="status" role="status" aria-live="polite">{loading ? 'Loading…' : `${items.length} shown${next ? ', more available' : ''}`}</p>
      {error && <p role="alert" className="error">{error}</p>}
      {!loading && !error && items.length === 0 && <p>Nothing recorded yet.</p>}
      <ol className="queue" aria-label="Audit trail, newest first">
        {items.map((item) => <AuditRow key={item.id} item={item} />)}
      </ol>
      {next && <button type="button" onClick={loadMore} disabled={loading}>Load more</button>}
    </>
  );
}
