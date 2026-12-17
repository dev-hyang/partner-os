import { useState, type FormEvent } from 'react';
import type { SignalView } from '../api/types';
import type { Run } from './useActions';

interface Props {
  signals: SignalView[];
  version: number;
  busy: boolean;
  run: Run;
}

/** Split (ADR-0019 §3): the chosen signals leave for a new open Candidate; at least one stays. Also undoes a merge. */
export function SplitPanel({ signals, version, busy, run }: Props) {
  const [chosen, setChosen] = useState<Set<string>>(new Set());
  const flip = (id: string) => setChosen((current) => {
    const next = new Set(current);
    if (!next.delete(id)) {
      next.add(id);
    }
    return next;
  });
  const valid = chosen.size > 0 && chosen.size < signals.length;
  const submit = (event: FormEvent) => {
    event.preventDefault();
    void run('split', { version, signalIds: [...chosen] }, `Split off ${chosen.size} signal(s).`).then(() => setChosen(new Set()));
  };

  return (
    <form className="action-form" onSubmit={submit} aria-labelledby="split-heading">
      <h3 id="split-heading">Split off signals</h3>
      <fieldset>
        <legend className="muted">Choose the signals that are a different need. At least one must stay.</legend>
        {signals.map((signal) => (
          <label key={signal.id} className="check">
            <input type="checkbox" checked={chosen.has(signal.id)} onChange={() => flip(signal.id)} />
            {signal.title ?? signal.key} <span className="muted">({signal.source})</span>
          </label>
        ))}
      </fieldset>
      <button type="submit" disabled={busy || !valid}>Split off selected</button>
    </form>
  );
}
