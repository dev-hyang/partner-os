import { useId, useState, type FormEvent } from 'react';
import type { Schedule, ScheduleInput } from '../api/scheduling';
import { inZone } from '../runs/format';
import { browserTimeZone, PRESETS, presetOf } from './presets';
import { SourcePicker } from './SourcePicker';
import { useNextFires } from './useNextFires';

interface Props {
  schedule: Schedule | null;
  sources: string[];
  onSave: (input: ScheduleInput) => Promise<string | null>;
  onCancel: () => void;
}

function initial(schedule: Schedule | null): ScheduleInput {
  return schedule
    ? { ...schedule }
    : { name: '', cron: '0 8 * * 1-5', timeZone: browserTimeZone(), sources: [], lookBackMinutes: 240, catchUpMinutes: 60, enabled: true };
}

/** Create or edit a schedule (PRD S1 §5.4, US-7). The server validates; its message names the field it refused. */
export function ScheduleForm({ schedule, sources, onSave, onCancel }: Props) {
  const id = useId();
  const [input, setInput] = useState<ScheduleInput>(() => initial(schedule));
  const [problem, setProblem] = useState<string | null>(null);
  const [busy, setBusy] = useState(false);
  const preview = useNextFires(input.cron, input.timeZone);
  const set = (patch: Partial<ScheduleInput>) => setInput((current) => ({ ...current, ...patch }));
  const field = problem?.split(':')[0] ?? null;
  const invalid = (name: string) => (field === name ? { 'aria-invalid': true, 'aria-describedby': `${id}-problem` } : {});

  async function submit(event: FormEvent) {
    event.preventDefault();
    setBusy(true);
    const result = await onSave({ ...input, revision: schedule?.revision });
    setBusy(false);
    setProblem(result);
  }

  return (
    <form className="action-form" onSubmit={(e) => void submit(e)} aria-labelledby={`${id}-title`}>
      <h3 id={`${id}-title`}>{schedule ? `Edit “${schedule.name}”` : 'New schedule'}</h3>
      {problem && <p id={`${id}-problem`} role="alert" className="error">{problem}</p>}
      <label htmlFor={`${id}-name`}>Name</label>
      <input id={`${id}-name`} value={input.name} maxLength={100} required onChange={(e) => set({ name: e.target.value })} {...invalid('name')} />
      <label htmlFor={`${id}-preset`}>When</label>
      <select id={`${id}-preset`} value={presetOf(input.cron)} onChange={(e) => e.target.value !== 'custom' && set({ cron: e.target.value })}>
        {PRESETS.map((p) => <option key={p.cron} value={p.cron}>{p.label}</option>)}
        <option value="custom">Custom cron expression</option>
      </select>
      <label htmlFor={`${id}-cron`}>Cron (minute hour day month weekday)</label>
      <input id={`${id}-cron`} value={input.cron} spellCheck={false} onChange={(e) => set({ cron: e.target.value })} {...invalid('cron')} />
      <label htmlFor={`${id}-tz`}>Time zone (IANA, for example America/Chicago)</label>
      <input id={`${id}-tz`} value={input.timeZone} spellCheck={false} onChange={(e) => set({ timeZone: e.target.value })} {...invalid('timeZone')} />
      <div aria-live="polite" className="meta">
        {preview.problem ? <>Preview: {preview.problem}</> : <>Next: {preview.fires.map((f) => inZone(f, input.timeZone)).join(' · ') || '…'}</>}
      </div>
      <SourcePicker legend="Sources" sources={sources} chosen={input.sources} onChange={(next) => set({ sources: next })} />
      <label htmlFor={`${id}-look`}>Look-back on a first scan (minutes)</label>
      <input id={`${id}-look`} type="number" min={1} max={43200} value={input.lookBackMinutes}
        onChange={(e) => set({ lookBackMinutes: Number(e.target.value) })} {...invalid('lookBackMinutes')} />
      <label htmlFor={`${id}-catch`}>Catch-up window after a missed fire (minutes, 0 = none)</label>
      <input id={`${id}-catch`} type="number" min={0} max={1440} value={input.catchUpMinutes}
        onChange={(e) => set({ catchUpMinutes: Number(e.target.value) })} {...invalid('catchUpMinutes')} />
      <label className="check"><input type="checkbox" checked={input.enabled} onChange={(e) => set({ enabled: e.target.checked })} /> Enabled</label>
      <div className="row">
        <button type="submit" disabled={busy}>{busy ? 'Saving…' : 'Save schedule'}</button>
        <button type="button" className="secondary" onClick={onCancel}>Cancel</button>
      </div>
    </form>
  );
}
