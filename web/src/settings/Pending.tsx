/** A read-only tab that has not loaded yet, or could not. */
export function Pending({ error }: { error: string | null }) {
  return error ? <p role="alert" className="error">{error}</p> : <p role="status">Loading…</p>;
}
