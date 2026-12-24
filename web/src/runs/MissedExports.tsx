import type { MissedExport } from '../api/scheduling';
import { local } from './format';

/** Warns that the queue may be missing messages because an export stopped. It goes away when the export runs again. */
export function MissedExports({ missed }: { missed: MissedExport[] }) {
  if (missed.length === 0) return null;
  return (
    <div role="alert" className="banner">
      <p>
        <span aria-hidden="true">! </span>
        New messages may be missing. No recent export for:{' '}
        {missed.map((m) => `${m.source} (${m.lastExportAt ? `last ${local(m.lastExportAt)}` : 'never exported'})`).join(', ')}.
        {' '}Check that the export task ran and that Claude Code is signed in.
      </p>
    </div>
  );
}
