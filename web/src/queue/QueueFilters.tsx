import type { QueueFilter } from '../api/types';

const OPTIONS: Record<keyof QueueFilter, { label: string; values: string[] }> = {
  state: { label: 'State', values: ['open', 'snoozed', 'accepted', 'dismissed', 'merged'] },
  type: { label: 'Type', values: ['', 'incident', 'bug', 'feature', 'question', 'chore'] },
  urgency: { label: 'Urgency', values: ['', 'critical', 'high', 'normal', 'low'] },
  needsHuman: { label: 'Needs a human', values: ['', 'true', 'false'] },
  source: { label: 'Source', values: ['', 'email', 'chat', 'tracker', 'mr'] },
  sort: { label: 'Sort by', values: ['', 'newest'] },
};

function optionLabel(field: keyof QueueFilter, value: string): string {
  if (field === 'sort') {
    return value === 'newest' ? 'Newest message' : 'Urgency (advisory)';
  }
  if (value === '') {
    return 'Any';
  }
  if (field === 'needsHuman') {
    return value === 'true' ? 'Yes' : 'No';
  }
  return value;
}

export function QueueFilters({ filter, onChange }: { filter: QueueFilter; onChange: (next: QueueFilter) => void }) {
  return (
    <form className="filters" aria-label="Filter and sort the queue" onSubmit={(e) => e.preventDefault()}>
      {(Object.keys(OPTIONS) as (keyof QueueFilter)[]).map((field) => (
        <div key={field} className="field">
          <label htmlFor={`filter-${field}`}>{OPTIONS[field].label}</label>
          <select id={`filter-${field}`} value={filter[field]}
            onChange={(e) => onChange({ ...filter, [field]: e.target.value })}>
            {OPTIONS[field].values.map((value) => (
              <option key={value} value={value}>{optionLabel(field, value)}</option>
            ))}
          </select>
        </div>
      ))}
    </form>
  );
}
