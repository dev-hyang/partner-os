import { Navigate, NavLink, Route, Routes } from 'react-router';
import { AuditTab } from './AuditTab';
import { CatalogTab, ClassificationTab } from './ClassificationTabs';
import { GeneralTab } from './GeneralTab';
import { AgentsTab, MembersTab, PolicyTab } from './ReadOnlyTabs';
import { SchedulesTab } from './SchedulesTab';
import { SourcesTab } from './SourcesTab';

/** Settings (PRD S1 §5.6). Each tab is a page with its own address, so tabs are links, not an ARIA tab list. */
export function SettingsPage() {
  return (
    <main id="main" tabIndex={-1}>
      <h1>Settings</h1>
      <nav aria-label="Settings" className="subnav">
        <NavLink to="/settings/general">General</NavLink>
        <NavLink to="/settings/members">Members</NavLink>
        <NavLink to="/settings/sources">Sources</NavLink>
        <NavLink to="/settings/schedules">Schedules</NavLink>
        <NavLink to="/settings/classification">Classification</NavLink>
        <NavLink to="/settings/catalog">Catalog</NavLink>
        <NavLink to="/settings/agents">Agents</NavLink>
        <NavLink to="/settings/policy">Policy</NavLink>
        <NavLink to="/settings/audit">Audit</NavLink>
      </nav>
      <Routes>
        <Route index element={<Navigate to="/settings/general" replace />} />
        <Route path="general" element={<GeneralTab />} />
        <Route path="members" element={<MembersTab />} />
        <Route path="sources" element={<SourcesTab />} />
        <Route path="classification" element={<ClassificationTab />} />
        <Route path="catalog" element={<CatalogTab />} />
        <Route path="audit" element={<AuditTab />} />
        <Route path="agents" element={<AgentsTab />} />
        <Route path="policy" element={<PolicyTab />} />
        <Route path="schedules" element={<SchedulesTab />} />
        <Route path="*" element={<p>There is no such settings tab.</p>} />
      </Routes>
    </main>
  );
}
