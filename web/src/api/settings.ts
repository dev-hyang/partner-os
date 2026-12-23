// Shapes of /api/v1/settings (src/Modules/PartnerOs.Access/Settings).

import type { RunSource } from './scheduling';

export type SettingsTab = 'general' | 'schedules' | 'sources';

export interface GeneralDocument {
  name: string;
  /** IANA id, for example America/Chicago. */
  timeZone: string;
  workingHours: { start: string; end: string; days: string[] };
  runRetentionDays: number;
}

export interface GeneralView {
  /** Sent back with a save; a stale one gets 409. 0 = still the defaults. */
  version: number;
  changedBy: string | null;
  changedAt: string | null;
  document: GeneralDocument;
  minRetentionDays: number;
  maxRetentionDays: number;
}

export interface SourceView {
  name: string;
  enabled: boolean;
  /** Null when no scan of it is in the run log. */
  lastScan: { runId: string; status: RunSource['status']; startedAt: string } | null;
}

export interface SourcesView {
  /** Sent back with a change; a stale one gets 409. 0 = nobody has changed a switch. */
  version: number;
  sources: SourceView[];
}

export interface MembersView {
  members: { userId: string; role: string; joinedAt: string }[];
}

/** GET /api/v1/triage/setup: what the Agents, Policy and Classification tabs show. */
export interface TriageSetup {
  model: string;
  promptVersion: string;
  secondOpinion: string;
  /** from: the least confidence batch accept takes for this model; null = it takes none. */
  batchAccept: { model: string; from: number | null }[];
  redactionEnabled: boolean;
  classification: { types: string[]; urgencies: string[]; needsHumanBelow: number; duplicateFrom: number };
}

/** GET /api/v1/triage/catalog. */
export interface CatalogView {
  services: { id: string; summary: string; contracts: string[]; upstream: string[]; downstream: string[] }[];
}

/** One stored audit row; values are shown as stored, so a redaction token stays a token. */
export interface AuditItem {
  id: string;
  at: string;
  actor: string;
  action: string;
  target: string;
  decision: 'allow' | 'deny' | 'needs_approval';
  before: Record<string, unknown> | null;
  after: Record<string, unknown> | null;
}

/** GET /api/v1/audit. scope: whose rows this account may see. */
export interface AuditPage {
  scope: 'all' | 'own';
  items: AuditItem[];
  next: string | null;
}

export interface SettingsChange {
  path: string;
  before: unknown;
  after: unknown;
}

export interface SettingsVersion {
  version: number;
  /** The schedule revision a run records; null for tabs that are plain documents. */
  revision: number | null;
  changedBy: string;
  changedAt: string;
  restoredFrom: number | null;
  changes: SettingsChange[];
}
