import { useState, type FormEvent } from 'react';
import { Link } from 'react-router';
import type { BatchPreview, BatchResult } from '../api/types';
import { useSession } from '../auth/session';
import { useBatch } from './useBatch';

function Excluded({ excluded }: { excluded: Record<string, number> }) {
  const rows = Object.entries(excluded);
  if (rows.length === 0) return null;
  return (
    <details>
      <summary>Left out ({rows.reduce((sum, [, n]) => sum + n, 0)})</summary>
      <ul>{rows.map(([reason, n]) => <li key={reason}>{n} · {reason}</li>)}</ul>
    </details>
  );
}

function Outcome({ result, preview }: { result: BatchResult; preview: BatchPreview }) {
  const title = (id: string) => preview.items.find((i) => i.id === id)?.title ?? id;
  return (
    <section aria-labelledby="outcome-heading">
      <h2 id="outcome-heading">Accepted {result.accepted.length}</h2>
      {result.skipped.length > 0 && (
        <ul aria-label="Skipped">
          {result.skipped.map((s) => <li key={s.id}>Skipped <Link to={`/candidates/${s.id}`}>{title(s.id)}</Link>: {s.reason}</li>)}
        </ul>
      )}
    </section>
  );
}

interface FormProps {
  preview: BatchPreview;
  busy: boolean;
  allowed: boolean;
  accept: (ids: string[]) => Promise<void>;
}

/** The previewed items, all ticked at first. Keyed by the token, so a new preview starts from a fresh selection. */
function PreviewForm({ preview, busy, allowed, accept }: FormProps) {
  const [chosen, setChosen] = useState<Set<string>>(() => new Set(preview.items.map((i) => i.id)));
  const flip = (id: string) => setChosen((current) => {
    const next = new Set(current);
    if (!next.delete(id)) next.add(id);
    return next;
  });
  const submit = (event: FormEvent) => {
    event.preventDefault();
    void accept([...chosen]);
  };

  return (
    <form onSubmit={submit} aria-labelledby="preview-heading">
      <h2 id="preview-heading">Would accept ({preview.items.length})</h2>
      {preview.items.length === 0 && <p>Nothing qualifies right now.</p>}
      <fieldset className="batch-list">
        <legend className="muted">Untick anything you want to review on its own.</legend>
        {preview.items.map((item) => (
          <label key={item.id} className="check">
            <input type="checkbox" checked={chosen.has(item.id)} onChange={() => flip(item.id)} />
            <span>{item.title ?? 'Untitled signal'} <span className="muted">· {item.type} · {item.urgency} · {item.confidence?.toFixed(2)}</span></span>
          </label>
        ))}
      </fieldset>
      <Excluded excluded={preview.excluded} />
      <button type="submit" disabled={busy || chosen.size === 0 || !allowed} aria-describedby={allowed ? undefined : 'batch-blocked'}>
        Accept {chosen.size} candidate{chosen.size === 1 ? '' : 's'}
      </button>
      {!allowed && <span id="batch-blocked" className="muted"> Requires Member</span>}
    </form>
  );
}

/** Previewed batch accept: the reviewer sees exactly what will be accepted, may untick items, then confirms. */
export function BatchPage() {
  const { preview, result, error, busy, accept, reload } = useBatch();
  const session = useSession();

  return (
    <main id="main" tabIndex={-1}>
      <p><Link to="/">← Back to the queue</Link></p>
      <h1>Batch accept</h1>
      <p className="muted">Only open candidates that are confident by their model's measured threshold, need no human, carry no injection
        suspicion and have no unconfirmed duplicate or related candidate. At most 20.</p>
      {error && <p role="alert" className="error">{error}</p>}
      {!preview && !error && <p role="status">Loading the preview…</p>}
      {preview && result && <Outcome result={result} preview={preview} />}
      {preview && result && <button type="button" onClick={() => void reload()}>Preview again</button>}
      {preview && !result && <PreviewForm key={preview.token} preview={preview} busy={busy} allowed={session.can('queue.act')} accept={accept} />}
    </main>
  );
}
