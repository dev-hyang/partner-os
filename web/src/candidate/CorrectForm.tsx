import { useState, type FormEvent } from 'react';
import type { SignalView } from '../api/types';
import type { Run } from './useActions';

const CHOICES: Record<string, string[]> = {
  type: ['feature', 'bug', 'question', 'incident', 'chore'],
  urgency: ['critical', 'high', 'normal', 'low'],
};

const SERVICE = /^[a-z0-9][a-z0-9-]{0,63}$/;

interface Props {
  signals: SignalView[];
  version: number;
  busy: boolean;
  run: Run;
}

/**
 * Correct (ADR-0019 §5): set the right type, urgency or service for one member signal. The model's answer is kept
 * next to the correction as evaluation feedback. Duplicate links are corrected with Merge and Split.
 */
export function CorrectForm({ signals, version, busy, run }: Props) {
  const [signalId, setSignalId] = useState(signals[0]?.id ?? '');
  const [field, setField] = useState('urgency');
  const [value, setValue] = useState('');
  const choices = CHOICES[field];
  const valid = signalId !== '' && (choices ? choices.includes(value) : SERVICE.test(value));
  const submit = (event: FormEvent) => {
    event.preventDefault();
    void run('correct', { version, signalId, field, value }, `Corrected ${field} to ${value}.`).then(() => setValue(''));
  };

  return (
    <form className="action-form" onSubmit={submit} aria-labelledby="correct-heading">
      <h3 id="correct-heading">Correct the classification</h3>
      {signals.length > 1 && (
        <label>Signal
          <select value={signalId} onChange={(e) => setSignalId(e.target.value)}>
            {signals.map((s) => <option key={s.id} value={s.id}>{s.title ?? s.key} ({s.source})</option>)}
          </select>
        </label>
      )}
      <label>Field
        <select value={field} onChange={(e) => { setField(e.target.value); setValue(''); }}>
          <option value="type">Type</option>
          <option value="urgency">Urgency</option>
          <option value="service">Service</option>
        </select>
      </label>
      {choices ? (
        <label>Correct value
          <select value={value} onChange={(e) => setValue(e.target.value)}>
            <option value="">Choose…</option>
            {choices.map((c) => <option key={c} value={c}>{c}</option>)}
          </select>
        </label>
      ) : (
        <label>Correct service code
          <input value={value} onChange={(e) => setValue(e.target.value.trim())} placeholder="billing-service" aria-describedby="service-hint" />
          <span id="service-hint" className="muted">Lower-case letters, digits and hyphens.</span>
        </label>
      )}
      <button type="submit" disabled={busy || !valid}>Save correction</button>
    </form>
  );
}
