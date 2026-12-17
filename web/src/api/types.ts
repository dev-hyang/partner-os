// Shapes of /api/v1 (src/Modules/PartnerOs.Triage/Api/QueueModels.cs, Access AccessEndpoints.cs).

export interface AccessDecision {
  capability: string;
  allowed: boolean;
  reason: string | null;
}

export interface Me {
  userId: string;
  capabilities: AccessDecision[];
}

export interface QueueFlags {
  injection: boolean;
  disagreement: boolean;
  secrets: number;
}

export interface QueueItem {
  id: string;
  state: string;
  type: string | null;
  urgency: string | null;
  needsHuman: boolean;
  reasons: string[];
  signals: number;
  sources: string[];
  title: string | null;
  summary: string | null;
  confidence: number | null;
  flags: QueueFlags;
  updatedAt: string;
  /** Sent back with every action; a stale one gets 409 (ADR-0019 §3). */
  version: number;
  review: ReviewView;
}

export interface ReviewView {
  snoozedUntil: string | null;
  dismissReason: string | null;
  mergedInto: string | null;
}

export interface ActionResponse {
  id: string;
  state: string;
  version: number;
  created: string | null;
}

export interface QueuePage {
  items: QueueItem[];
  nextCursor: string | null;
}

export interface SignalView {
  id: string;
  key: string;
  source: string;
  author: string | null;
  receivedAt: string | null;
  title: string | null;
  body: string | null;
  status: string;
  type: string | null;
  urgency: string | null;
  service: string | null;
  summary: string | null;
  injection: string | null;
  confidence: number | null;
  reason: string | null;
  model: string | null;
  promptVersion: string | null;
}

export interface RelationView {
  kind: 'duplicate' | 'related' | 'upstream' | 'downstream';
  ref: string;
  score: number | null;
  evidence: string | null;
}

export interface CandidateDetail {
  candidate: QueueItem;
  signals: SignalView[];
  relations: RelationView[];
  cost: { inputTokens: number; outputTokens: number; usd: number | null };
}

export interface QueueFilter {
  state: string;
  type: string;
  urgency: string;
  needsHuman: '' | 'true' | 'false';
  source: string;
}
