import { local } from '../runs/format';

interface Props { paused: { at: string; by: string }; blocked: string | null; onResume: () => void }

/** Shown while "Pause all" is on (ADR-0020 condition 4). */
export function PausedNotice({ paused, blocked, onResume }: Props) {
  return (
    <div className="banner paused">
      <p><strong>All schedules are paused</strong> since {local(paused.at)} by {paused.by}. Nothing runs on its own; Scan now still works.</p>
      <button type="button" className="secondary" disabled={blocked !== null} onClick={onResume}
        aria-describedby={blocked ? 'schedules-blocked' : undefined}>Resume all</button>
    </div>
  );
}
