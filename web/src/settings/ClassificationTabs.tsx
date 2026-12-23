import type { CatalogView, TriageSetup } from '../api/settings';
import { Pending } from './Pending';
import { useLoaded } from './useLoaded';

const percent = (value: number) => `${Math.round(value * 100)}%`;

/** Settings → Classification: the labels and thresholds in use. An edit would need a new measurement first (CR-011). */
export function ClassificationTab() {
  const { view, error } = useLoaded<TriageSetup>('/triage/setup');
  if (!view) return <Pending error={error} />;
  const { types, urgencies, needsHumanBelow, duplicateFrom } = view.classification;
  return (
    <>
      <p>Read-only for now. Changing a label or a threshold changes the results, so each change has to be measured first.</p>
      <h2>Labels</h2>
      <dl className="facts">
        <dt>Types</dt><dd>{types.join(', ')}</dd>
        <dt>Urgency</dt><dd>{urgencies.join(', ')}</dd>
      </dl>
      <h2>Thresholds</h2>
      <dl className="facts">
        <dt>Needs a human</dt><dd>Below {percent(needsHumanBelow)} confidence, for {view.model}</dd>
        <dt>Possible duplicate</dt><dd>From {percent(duplicateFrom)} similarity</dd>
      </dl>
    </>
  );
}

const list = (values: string[]) => values.join(', ') || 'none';

/** Settings → Catalog: the services the classifier knows. It is part of the prompt, so it is edited in its file (CR-011). */
export function CatalogTab() {
  const { view, error } = useLoaded<CatalogView>('/triage/catalog');
  if (!view) return <Pending error={error} />;
  return (
    <>
      <p>Read-only for now. The classifier uses this list to find the service and the dependencies a signal is about.</p>
      {view.services.length === 0 && <p>No service catalog is configured.</p>}
      <ul className="queue" aria-label="Services">
        {view.services.map((s) => (
          <li key={s.id} className="queue-row">
            <article aria-labelledby={`service-${s.id}`}>
              <h2 id={`service-${s.id}`} className="row-title">{s.id}</h2>
              <p>{s.summary}</p>
              <dl className="facts">
                <dt>Contracts</dt><dd>{list(s.contracts)}</dd>
                <dt>Upstream</dt><dd>{list(s.upstream)}</dd>
                <dt>Downstream</dt><dd>{list(s.downstream)}</dd>
              </dl>
            </article>
          </li>
        ))}
      </ul>
    </>
  );
}
