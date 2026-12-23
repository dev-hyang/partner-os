import { useEffect, useRef } from 'react';
import { BrowserRouter, NavLink, Route, Routes, useLocation } from 'react-router';
import { SessionProvider } from './auth/SessionProvider';
import { SignInPage } from './auth/SignInPage';
import { useSession } from './auth/session';
import { CandidatePage } from './candidate/CandidatePage';
import { BatchPage } from './queue/BatchPage';
import { QueuePage } from './queue/QueuePage';
import { RunPage } from './runs/RunPage';
import { RunsPage } from './runs/RunsPage';
import { SchedulesPage } from './schedules/SchedulesPage';
import { SettingsPage } from './settings/SettingsPage';
import { InstanceBanner } from './ui/InstanceBanner';

/** Moves focus to the main region after navigation, so screen-reader users hear the new page. */
function useFocusOnNavigate() {
  const location = useLocation();
  const first = useRef(true);
  useEffect(() => {
    if (first.current) {
      first.current = false;
      return;
    }
    document.getElementById('main')?.focus();
  }, [location.pathname]);
}

function Shell() {
  const { me, loading, signOut } = useSession();
  useFocusOnNavigate();
  if (loading) {
    return <p role="status">Loading…</p>;
  }
  if (!me) {
    return <SignInPage />;
  }
  return (
    <>
      <a className="skip" href="#main">Skip to content</a>
      <header className="top">
        <span className="brand">Partner OS</span>
        <nav aria-label="Main">
          <NavLink to="/" end>Queue</NavLink>
          <NavLink to="/schedules">Schedules</NavLink>
          <NavLink to="/runs">Run log</NavLink>
          <NavLink to="/settings">Settings</NavLink>
        </nav>
        <span className="who">Signed in as {me.userId}</span>
        <button type="button" className="link" onClick={() => void signOut()}>Sign out</button>
      </header>
      <Routes>
        <Route path="/" element={<QueuePage />} />
        <Route path="/candidates/:id" element={<CandidatePage />} />
        <Route path="/batch" element={<BatchPage />} />
        <Route path="/schedules" element={<SchedulesPage />} />
        <Route path="/runs" element={<RunsPage />} />
        <Route path="/runs/:id" element={<RunPage />} />
        <Route path="/settings/*" element={<SettingsPage />} />
        <Route path="*" element={<main id="main" tabIndex={-1}><h1>Not found</h1></main>} />
      </Routes>
    </>
  );
}

export function App() {
  return (
    <BrowserRouter>
      <SessionProvider>
        <Shell />
        <InstanceBanner />
      </SessionProvider>
    </BrowserRouter>
  );
}
