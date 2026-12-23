import type { GeneralDocument } from '../api/settings';

const DAYS = [['mon', 'Mon'], ['tue', 'Tue'], ['wed', 'Wed'], ['thu', 'Thu'], ['fri', 'Fri'], ['sat', 'Sat'], ['sun', 'Sun']] as const;

type Hours = GeneralDocument['workingHours'];

interface Props { hours: Hours; disabled: boolean; describedBy?: string; onChange: (hours: Hours) => void }

/** Start, end and days, in the workspace's time zone. */
export function WorkingHoursFields({ hours, disabled, describedBy, onChange }: Props) {
  const toggle = (day: string, on: boolean) =>
    onChange({ ...hours, days: DAYS.map(([d]) => d).filter((d) => (d === day ? on : hours.days.includes(d))) });
  return (
    <fieldset disabled={disabled} aria-describedby={describedBy}>
      <legend className="label">Working hours</legend>
      <div className="row">
        <label>From <input type="time" value={hours.start} required onChange={(e) => onChange({ ...hours, start: e.target.value })} /></label>
        <label>To <input type="time" value={hours.end} required onChange={(e) => onChange({ ...hours, end: e.target.value })} /></label>
      </div>
      <div className="row">
        {DAYS.map(([day, name]) => (
          <label key={day} className="check"><input type="checkbox" checked={hours.days.includes(day)} onChange={(e) => toggle(day, e.target.checked)} /> {name}</label>
        ))}
      </div>
    </fieldset>
  );
}
