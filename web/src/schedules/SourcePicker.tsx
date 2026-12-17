interface Props {
  legend: string;
  sources: string[];
  chosen: string[];
  onChange: (next: string[]) => void;
}

/** Source checkboxes; none ticked means every configured source. */
export function SourcePicker({ legend, sources, chosen, onChange }: Props) {
  const toggle = (source: string) =>
    onChange(chosen.includes(source) ? chosen.filter((s) => s !== source) : [...chosen, source].sort());
  return (
    <fieldset>
      <legend className="label">{legend}</legend>
      <p className="meta">None ticked: every source.</p>
      <div className="row">
        {sources.map((source) => (
          <label key={source} className="check">
            <input type="checkbox" checked={chosen.includes(source)} onChange={() => toggle(source)} /> {source}
          </label>
        ))}
      </div>
    </fieldset>
  );
}
