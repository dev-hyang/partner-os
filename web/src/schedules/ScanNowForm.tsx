import { useState, type FormEvent } from 'react';
import { api } from '../api/client';
import { SourcePicker } from './SourcePicker';

interface Props {
  sources: string[];
  blocked: string | null;
  onQueued: () => void;
}

/** "Scan now" (PRD S1 §5.4): all or chosen sources, with an optional look-back. The run appears in the run log. */
export function ScanNowForm({ sources, blocked, onQueued }: Props) {
  const [chosen, setChosen] = useState<string[]>([]);
  const [lookBack, setLookBack] = useState('');
  const [note, setNote] = useState<{ text: string; error: boolean } | null>(null);
  const [busy, setBusy] = useState(false);

  async function submit(event: FormEvent) {
    event.preventDefault();
    setBusy(true);
    try {
      await api('/runs', 'POST', { sources: chosen, lookBackMinutes: lookBack ? Number(lookBack) : null });
      setNote({ text: 'Scan queued. It appears at the top of the run log.', error: false });
      onQueued();
    } catch (e) {
      setNote({ text: e instanceof Error ? e.message : 'Scan failed to start.', error: true });
    } finally {
      setBusy(false);
    }
  }

  return (
    <section aria-labelledby="scan-now-heading" className="actions">
      <h2 id="scan-now-heading">Scan now</h2>
      {blocked && <p className="muted" id="scan-blocked">Scan now unavailable: {blocked}.</p>}
      <form className="action-form" onSubmit={(e) => void submit(e)}>
        <SourcePicker legend="Sources to scan" sources={sources} chosen={chosen} onChange={setChosen} />
        <label htmlFor="scan-look">Look-back override (minutes, optional)</label>
        <input id="scan-look" type="number" min={1} max={43200} value={lookBack} onChange={(e) => setLookBack(e.target.value)} />
        {note && <p role={note.error ? 'alert' : 'status'} className={note.error ? 'error' : 'notice'}>{note.text}</p>}
        <div className="row">
          <button type="submit" disabled={busy || blocked !== null} aria-describedby={blocked ? 'scan-blocked' : undefined}>
            {busy ? 'Starting…' : 'Scan now'}
          </button>
        </div>
      </form>
    </section>
  );
}
