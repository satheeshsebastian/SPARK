export type PartChoice = 'int' | 'ext' | 'both' | '';

const OPTIONS: { value: Exclude<PartChoice, ''>; label: string }[] = [
  { value: 'int', label: 'Interior only' },
  { value: 'ext', label: 'Exterior only' },
  { value: 'both', label: 'Interior and exterior' },
];

/** SCR-013 "What should we decorate?": interior only, exterior only or both (AC-035). `invalid` marks that no part is chosen. */
export function PartToggle({ value, onChange, invalid = false, describedBy }: {
  value: PartChoice;
  onChange: (next: Exclude<PartChoice, ''>) => void;
  invalid?: boolean;
  describedBy?: string;
}) {
  return (
    <fieldset className="card" aria-invalid={invalid ? true : undefined} aria-describedby={describedBy}>
      <legend>What should we decorate?</legend>
      <div className="row">
        {OPTIONS.map((o) => (
          <label key={o.value}>
            <input type="radio" name="scope" value={o.value} checked={value === o.value} onChange={() => onChange(o.value)} /> {o.label}
          </label>
        ))}
      </div>
      <p className="small muted">Each part is priced separately. Pick one per home and season, or both.</p>
    </fieldset>
  );
}
