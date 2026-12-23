import type { MembersView, TriageSetup } from '../api/settings';
import { local } from '../runs/format';
import { useLoaded } from './useLoaded';

function Pending({ error }: { error: string | null }) {
  return error ? <p role="alert" className="error">{error}</p> : <p role="status">Loading…</p>;
}

/** Settings → Members: who is here. One local account in S1, so there is nobody to invite (ADR-0021 option 3). */
export function MembersTab() {
  const { view, error } = useLoaded<MembersView>('/settings/members');
  if (!view) return <Pending error={error} />;
  return (
    <>
      <p>This version has one local account, the Owner. Inviting people and changing roles comes with multi-user support (ADR-0021, option 3).</p>
      <ul className="queue" aria-label="Members">
        {view.members.map((m) => (
          <li key={m.userId} className="queue-row">
            <article>
              <h2 className="row-title">{m.userId}</h2>
              <p className="meta">{m.role} · joined {local(m.joinedAt)}</p>
            </article>
          </li>
        ))}
      </ul>
    </>
  );
}

const SECOND_OPINION: Record<string, string> = {
  off: 'Off',
  check: 'Check: a second call reviews uncertain signals, and a disagreement sends them to a person',
  resample: 'Resample: uncertain signals are classified twice, and a disagreement sends them to a person',
};

/** Settings → Agents: the classifier in use, read-only until S2. */
export function AgentsTab() {
  const { view, error } = useLoaded<TriageSetup>('/triage/setup');
  if (!view) return <Pending error={error} />;
  return (
    <>
      <p>Read-only for now. Limits on models, budgets, tools and autonomy come in S2, and editing comes with them.</p>
      <h2>Classifier</h2>
      <dl className="facts">
        <dt>Model</dt><dd>{view.model}</dd>
        <dt>Prompt version</dt><dd>{view.promptVersion}</dd>
        <dt>Second opinion</dt><dd>{SECOND_OPINION[view.secondOpinion] ?? view.secondOpinion}</dd>
      </dl>
    </>
  );
}

/** Settings → Policy: the rules the code enforces today, read-only until S2. */
export function PolicyTab() {
  const { view, error } = useLoaded<TriageSetup>('/triage/setup');
  if (!view) return <Pending error={error} />;
  return (
    <>
      <p>Read-only for now. Action levels and approvals come in S2, when agents can act. Today no agent can change another system.</p>
      <h2>Redaction</h2>
      <p>{view.redactionEnabled
        ? 'On. Names, addresses, hosts and secrets are replaced before a signal goes to a model. If redaction fails, the signal is not sent.'
        : 'Off in this instance. Signals go to the model as they are.'}</p>
      <h2>Batch accept</h2>
      <p>Batch accept takes a candidate only when its model’s confidence has been measured as reliable.</p>
      <dl className="facts">
        {view.batchAccept.map((rule) => (
          <div key={rule.model} className="fact">
            <dt>{rule.model}{rule.model === view.model && ' (in use)'}</dt>
            <dd>{rule.from === null ? 'Off: no reliable threshold measured' : `On from ${Math.round(rule.from * 100)}% confidence`}</dd>
          </div>
        ))}
      </dl>
    </>
  );
}
