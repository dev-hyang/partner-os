import type { QueueItem } from '../api/types';

/** Text labels, never colour alone (WCAG 1.4.1). Colour only reinforces the word. */
export function Badges({ item }: { item: QueueItem }) {
  return (
    <ul className="badges" aria-label="Labels">
      {item.urgency && <li className={`badge urgency-${item.urgency}`}>{item.urgency}</li>}
      {item.type && <li className="badge">{item.type}</li>}
      {item.needsHuman && <li className="badge warn">needs a human</li>}
      {item.reasons.map((reason) => <li key={reason} className="badge warn">{reason}</li>)}
      {item.flags.injection && <li className="badge danger">possible injection</li>}
      {item.flags.disagreement && !item.reasons.some((r) => r.startsWith('disagreement')) && (
        <li className="badge warn">second opinion disagreed</li>
      )}
      {item.flags.secrets > 0 && <li className="badge">{item.flags.secrets} secret(s) masked</li>}
    </ul>
  );
}
