import type { RelationView } from '../api/types';

const HEADINGS: Record<string, string> = {
  duplicate: 'Possible duplicates',
  related: 'Related',
  upstream: 'Depends on (upstream)',
  downstream: 'Affects (downstream)',
};

/** Relations are proposals, not decisions (ADR-0008); the evidence says why each was proposed. */
export function RelationsList({ relations }: { relations: RelationView[] }) {
  if (relations.length === 0) {
    return <p className="muted">No relations or dependencies.</p>;
  }
  const kinds = Object.keys(HEADINGS).filter((kind) => relations.some((r) => r.kind === kind));
  return (
    <>
      {kinds.map((kind) => (
        <section key={kind} aria-labelledby={`rel-${kind}`}>
          <h3 id={`rel-${kind}`}>{HEADINGS[kind]}</h3>
          <ul className="relations">
            {relations.filter((r) => r.kind === kind).map((r) => (
              <li key={`${r.kind}-${r.ref}`}>
                <code>{r.ref}</code>
                {r.score !== null && <> · score {r.score.toFixed(2)}</>}
                {r.evidence && <> · {r.evidence}</>}
              </li>
            ))}
          </ul>
        </section>
      ))}
    </>
  );
}
