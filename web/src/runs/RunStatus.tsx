// A run or source status as an icon and text, never colour alone (PRD §8).

const LOOK: Record<string, { icon: string; tone: string }> = {
  running: { icon: '⟳', tone: '' },
  succeeded: { icon: '✓', tone: 'ok' },
  partial: { icon: '!', tone: 'warn' },
  failed: { icon: '✕', tone: 'danger' },
  skipped: { icon: '–', tone: '' },
  cancelled: { icon: '■', tone: 'warn' },
  missed: { icon: '?', tone: 'warn' },
};

export function RunStatus({ status }: { status: string }) {
  const look = LOOK[status] ?? { icon: '·', tone: '' };
  return (
    <span className={`badge ${look.tone}`}>
      <span aria-hidden="true">{look.icon} </span>{status.replace('_', ' ')}
    </span>
  );
}
