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
  /** When the newest member message was received: the "newest" order. */
  latestMessageAt: string;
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
  /** ADR-0006 §3 rules that fired on the text (codes); a flag even when the model saw nothing. */
  injectionRules: string[];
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
  corrections: CorrectionView[];
}

/** A person's correction of a classifier field on a member signal (ADR-0019 §5). */
export interface CorrectionView {
  signalId: string;
  field: string;
  modelValue: string;
  correctedValue: string;
  at: string;
}

/** Batch accept preview (ADR-0019 §6): at most 20 items, a token naming exactly them, and why others were left out. */
export interface BatchPreview {
  items: QueueItem[];
  token: string;
  excluded: Record<string, number>;
}

export interface BatchResult {
  accepted: ActionResponse[];
  skipped: { id: string; reason: string }[];
}

export interface QueueFilter {
  state: string;
  type: string;
  urgency: string;
  needsHuman: '' | 'true' | 'false';
  source: string;
  /** Empty is the default order, by urgency. */
  sort: '' | 'newest';
}
