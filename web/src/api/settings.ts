// Shapes of /api/v1/settings (src/Modules/PartnerOs.Access/Settings).

export type SettingsTab = 'general' | 'schedules';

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
