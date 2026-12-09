import { useEffect, useRef, useState, type FormEvent } from 'react';
import { Link, Navigate } from 'react-router-dom';
import { LoadingState, UnauthorizedError, authHeaders, sessionCredential } from './Profile';

export interface PreferencesData {
  roomTypes: string[];
  styles: string[];
  colors: string[];
  specialRequests: string | null;
}

export type PreferencesSaveResult =
  | { status: 'ok'; preferences: PreferencesData }
  | { status: 'invalid'; fields: Record<string, string> };

export const ROOM_OPTIONS = ['Entryway', 'Living room', 'Dining room', 'Kitchen', 'Bedroom', 'Porch', 'Yard'];
export const STYLE_OPTIONS = ['Classic', 'Cottage', 'Modern', 'Rustic', 'Coastal', 'Minimal'];
export const COLOR_OPTIONS = ['Red and gold', 'Sage and blush', 'White and silver', 'Burnt orange', 'Teal'];

export async function loadPreferences(): Promise<PreferencesData> {
  const res = await fetch('/api/v1/me/preferences', { headers: authHeaders() });
  if (res.status === 401) throw new UnauthorizedError();
  if (!res.ok) throw new Error('Could not load preferences');
  return (await res.json()) as PreferencesData;
}

export async function savePreferences(p: PreferencesData): Promise<PreferencesSaveResult> {
  const res = await fetch('/api/v1/me/preferences', {
    method: 'PUT',
    headers: authHeaders({ 'Content-Type': 'application/json' }),
    body: JSON.stringify(p),
  });
  if (res.status === 401) throw new UnauthorizedError();
  if (res.status === 422) {
    const b = (await res.json()) as { fields?: Record<string, string> };
    return { status: 'invalid', fields: b.fields ?? {} };
  }
  if (!res.ok) throw new Error('Could not save preferences');
  return { status: 'ok', preferences: (await res.json()) as PreferencesData };
}

function ChipGroup({ legend, options, selected, error, onToggle }: {
  legend: string;
  options: string[];
  selected: string[];
  error?: string;
  onToggle: (value: string) => void;
}) {
  return (
    <fieldset>
      <legend>{legend}</legend>
      <div className="chips" role="group">
        {options.map((o) => {
          const on = selected.includes(o);
          return (
            <button key={o} type="button" className="chip" aria-pressed={on} onClick={() => onToggle(o)}>
              {o}
            </button>
          );
        })}
      </div>
      {error && <p className="error" role="alert">{error}</p>}
    </fieldset>
  );
}

type View = 'loading' | 'default' | 'error';

/** SCR-007 Account: decorating preferences (states: default, loading, error). AC-010. */
export function Preferences({ load = loadPreferences, save = savePreferences }: {
  load?: () => Promise<PreferencesData>;
  save?: (p: PreferencesData) => Promise<PreferencesSaveResult>;
}) {
  const [view, setView] = useState<View>('loading');
  const [signedOut, setSignedOut] = useState(sessionCredential() === null);
  const [rooms, setRooms] = useState<string[]>([]);
  const [styles, setStyles] = useState<string[]>([]);
  const [colors, setColors] = useState<string[]>([]);
  const [special, setSpecial] = useState('');
  const [errors, setErrors] = useState<Record<string, string>>({});
  const [saving, setSaving] = useState(false);
  const [saved, setSaved] = useState(false);
  const [attempt, setAttempt] = useState(0);
  const savedRef = useRef<HTMLDivElement>(null);

  const apply = (p: PreferencesData) => {
    setRooms(p.roomTypes ?? []);
    setStyles(p.styles ?? []);
    setColors(p.colors ?? []);
    setSpecial(p.specialRequests ?? '');
  };

  useEffect(() => {
    if (signedOut) return;
    let cancelled = false;
    load().then(
      (p) => {
        if (cancelled) return;
        apply(p);
        setView('default');
      },
      (e: unknown) => {
        if (cancelled) return;
        if (e instanceof UnauthorizedError) setSignedOut(true);
        else setView('error');
      },
    );
    return () => {
      cancelled = true;
    };
  }, [load, signedOut, attempt]);

  useEffect(() => {
    if (saved) savedRef.current?.focus();
  }, [saved]);

  const toggle = (list: string[], set: (v: string[]) => void) => (value: string) => {
    setSaved(false);
    set(list.includes(value) ? list.filter((v) => v !== value) : [...list, value]);
  };

  async function onSubmit(e: FormEvent) {
    e.preventDefault();
    setSaving(true);
    setSaved(false);
    setErrors({});
    try {
      const r = await save({ roomTypes: rooms, styles, colors, specialRequests: special.trim() || null });
      if (r.status === 'ok') {
        apply(r.preferences);
        setSaved(true);
      } else {
        setErrors(r.fields);
      }
    } catch (err) {
      if (err instanceof UnauthorizedError) setSignedOut(true);
      else setView('error');
    } finally {
      setSaving(false);
    }
  }

  if (signedOut) return <Navigate to="/signin" replace />;
  if (view === 'loading') return <LoadingState label="Account: decorating preferences: loading state" text="Loading preferences..." />;

  if (view === 'error') {
    return (
      <section aria-label="Account: decorating preferences: error state">
        <div className="alert error" role="alert">
          <div>
            <strong>Something went wrong.</strong> Preferences were not saved.
            <p style={{ margin: '.5rem 0 0' }}>
              <button type="button" className="btn small secondary" onClick={() => { setView('loading'); setAttempt((n) => n + 1); }}>Try again</button>
            </p>
          </div>
        </div>
      </section>
    );
  }

  return (
    <section aria-label="Account: decorating preferences: default state">
      <h1>Decorating preferences</h1>
      <div className="chips" role="group" aria-label="Account sections">
        <Link className="chip" to="/account/profile">Contact</Link>
        <Link className="chip" to="/account/homes">Homes</Link>
        <Link className="chip on" to="/account/preferences" aria-current="true">Preferences</Link>
        <Link className="chip" to="/account/privacy">Privacy and data</Link>
      </div>
      <form className="card" style={{ maxWidth: 720 }} onSubmit={onSubmit} noValidate>
        <ChipGroup legend="Rooms you decorate" options={ROOM_OPTIONS} selected={rooms} error={errors.roomTypes} onToggle={toggle(rooms, setRooms)} />
        <ChipGroup legend="Favorite styles" options={STYLE_OPTIONS} selected={styles} error={errors.styles} onToggle={toggle(styles, setStyles)} />
        <ChipGroup legend="Favorite colors" options={COLOR_OPTIONS} selected={colors} error={errors.colors} onToggle={toggle(colors, setColors)} />
        <div className="field">
          <label htmlFor="special">Special requests</label>
          <textarea
            id="special"
            name="special"
            value={special}
            aria-invalid={errors.specialRequests ? true : undefined}
            aria-describedby={errors.specialRequests ? 'special-err' : undefined}
            onChange={(e) => { setSpecial(e.target.value); setSaved(false); }}
          />
          {errors.specialRequests && <p id="special-err" className="error" role="alert">{errors.specialRequests}</p>}
        </div>
        <button className="btn" type="submit" disabled={saving}>Save preferences</button>
      </form>
      {saved && (
        <div ref={savedRef} tabIndex={-1}>
          <div className="alert success" role="status">Preferences saved. Your home page will reflect them.</div>
        </div>
      )}
    </section>
  );
}
