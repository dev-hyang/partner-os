import type { Session } from './session';

/** Why the user may not use a capability ("Requires Member"), or null when they may (PRD §5.6). */
export function blockedReason(session: Session, capability: string): string | null {
  if (session.can(capability)) return null;
  return session.me?.capabilities.find((c) => c.capability === capability)?.reason ?? 'Not allowed';
}
