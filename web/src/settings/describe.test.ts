import { describe as inWords, readable } from './describe';

describe('settings changes in words', () => {
  it('names the entry, the field and both values', () => {
    expect(inWords({ path: 'schedules[Mornings].lookbackMinutes', before: 60, after: 120 })).toBe('Mornings: lookback minutes: 60 → 120');
    expect(inWords({ path: 'schedules[Mornings]', before: null, after: { id: '1' } })).toBe('Mornings added');
    expect(inWords({ path: 'schedules[Mornings]', before: { id: '1' }, after: null })).toBe('Mornings removed');
    expect(inWords({ path: 'workingHours.days', before: ['mon'], after: [] })).toBe('working hours: days: mon → none');
  });

  it('never shows JSON', () => {
    expect(inWords({ path: 'workingHours', before: null, after: { start: '09:00', days: ['mon', 'tue'] } }))
      .toBe('working hours: days mon, tue; start 09:00');
    expect(inWords({ path: 'schedules', before: [], after: [{ name: 'A', enabled: true }, { name: 'B', enabled: false }] }))
      .toBe('schedules: none → enabled on; name A | enabled off; name B');
  });

  it('puts a refused field in words', () => {
    expect(readable('timeZone: use an IANA time zone.')).toBe('Time zone: use an IANA time zone.');
    expect(readable('Saving failed.')).toBe('Saving failed.');
  });
});
