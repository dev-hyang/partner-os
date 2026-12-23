import { Navigate, NavLink, Route, Routes } from 'react-router';
import { GeneralTab } from './GeneralTab';
import { SchedulesTab } from './SchedulesTab';

/** Settings (PRD S1 §5.6). Each tab is a page with its own address, so tabs are links, not an ARIA tab list. */
export function SettingsPage() {
  return (
    <main id="main" tabIndex={-1}>
      <h1>Settings</h1>
      <nav aria-label="Settings" className="subnav">
        <NavLink to="/settings/general">General</NavLink>
        <NavLink to="/settings/schedules">Schedules</NavLink>
      </nav>
      <Routes>
        <Route index element={<Navigate to="/settings/general" replace />} />
        <Route path="general" element={<GeneralTab />} />
        <Route path="schedules" element={<SchedulesTab />} />
        <Route path="*" element={<p>There is no such settings tab.</p>} />
      </Routes>
    </main>
  );
}
