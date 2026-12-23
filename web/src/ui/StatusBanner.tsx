import { useEffect, useRef } from 'react';

export interface Status {
  tone: 'ok' | 'error';
  /** What happened, in a word or two: "Saved." */
  title: string;
  /** What it means and the next step: "Audited. An Owner can restore the earlier version." */
  text: string;
}

/** The answer to every 409: the page has already loaded the newer copy. */
export const CHANGED: Status = {
  tone: 'error', title: 'Not saved.', text: 'This item changed since you opened it. The latest copy is loaded; check it and try again.',
};

export function failed(e: unknown, fallback: string): Status {
  return { tone: 'error', title: 'That did not work.', text: e instanceof Error ? e.message : fallback };
}

/** One banner per page for the result of the last action. It takes focus, since the control that was used may be gone. */
export function StatusBanner({ status, onClose }: { status: Status | null; onClose: () => void }) {
  const ref = useRef<HTMLDivElement>(null);
  useEffect(() => { if (status) ref.current?.focus(); }, [status]);
  if (!status) return null;
  return (
    <div ref={ref} tabIndex={-1} role={status.tone === 'error' ? 'alert' : 'status'} className={`status-banner ${status.tone === 'error' ? 'error' : 'notice'}`}>
      <p><strong>{status.title}</strong> {status.text}</p>
      <button type="button" className="secondary" onClick={onClose}>Close</button>
    </div>
  );
}
