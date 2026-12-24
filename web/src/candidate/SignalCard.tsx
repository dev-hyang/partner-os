import type { CorrectionView, SignalView } from '../api/types';
import { ruleLabel } from './injectionRules';

/** One member signal. Title, author and body are untrusted source text (ADR-0006), shown as text only. */
export function SignalCard({ signal, corrections = [] }: { signal: SignalView; corrections?: CorrectionView[] }) {
  return (
    <article className="signal" aria-labelledby={`signal-${signal.id}`}>
      <h3 id={`signal-${signal.id}`}>{signal.title ?? signal.key}</h3>
      <p className="meta">
        <span className="badge">{signal.source}</span> {signal.key}
        {signal.author && <> · from {signal.author}</>}
        {signal.receivedAt && <> · <time dateTime={signal.receivedAt}>{new Date(signal.receivedAt).toLocaleString()}</time></>}
      </p>
      {signal.body && (
        <details>
          <summary>Original text</summary>
          <div className="body">{signal.body}</div>
        </details>
      )}
      <dl className="facts">
        <dt>Status</dt><dd>{signal.status}{signal.reason && ` (${signal.reason})`}</dd>
        {signal.type && <><dt>Type</dt><dd>{signal.type}</dd></>}
        {signal.urgency && <><dt>Urgency (advisory)</dt><dd>{signal.urgency}</dd></>}
        {signal.service && <><dt>Service</dt><dd>{signal.service}</dd></>}
        {signal.confidence !== null && <><dt>Confidence</dt><dd>{signal.confidence.toFixed(2)}</dd></>}
        {signal.injection && signal.injection !== 'none' && <><dt>Injection (model)</dt><dd>{signal.injection}</dd></>}
        {signal.injectionRules.length > 0 && (
          <><dt>Injection (rules)</dt><dd>{signal.injectionRules.map(ruleLabel).join(', ')}</dd></>
        )}
        {signal.model && <><dt>Model</dt><dd>{signal.model} · {signal.promptVersion}</dd></>}
      </dl>
      {signal.summary && <p className="summary"><span className="label">Model summary:</span> {signal.summary}</p>}
      {corrections.length > 0 && (
        <ul className="corrections" aria-label="Corrections">
          {corrections.map((c) => (
            <li key={`${c.field}-${c.at}`}>Corrected {c.field}: {c.modelValue} → <strong>{c.correctedValue}</strong></li>
          ))}
        </ul>
      )}
    </article>
  );
}
