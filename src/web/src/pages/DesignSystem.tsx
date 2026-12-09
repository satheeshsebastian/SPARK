import { Field } from '../components/Field';

export type DesignSystemState = 'default' | 'states';

const SEASON_SWATCHES = [
  { name: 'Fall', hex: '#a84a14', note: 'Burnt orange' },
  { name: 'Spring', hex: '#3f7a51', note: 'Sage' },
  { name: 'Christmas', hex: '#9e1b32', note: 'Cranberry' },
  { name: 'Summer', hex: '#0f7c80', note: 'Teal' },
  { name: 'Admin', hex: '#2f5d50', note: 'Evergreen' },
];

const NEUTRAL_SWATCHES = [
  { name: 'Background', hex: '#fbf6ee', dark: true },
  { name: 'Surface alt', hex: '#f4ebdd', dark: true },
  { name: 'Ink', hex: '#2b2320' },
  { name: 'Ink muted', hex: '#6b5f57' },
  { name: 'Gold', hex: '#b8893a' },
  { name: 'Success', hex: '#2e7d4f' },
  { name: 'Warning', hex: '#8a5a00' },
  { name: 'Danger', hex: '#b3261e' },
  { name: 'Info', hex: '#1f5f8b' },
];

const ARTS = [
  { alt: 'Pumpkin porch scene in Fall colors', from: '#f7d9bd', to: '#e08a4a', shape: '#b5541c' },
  { alt: 'Spring flowers in a garden', from: '#fde4ec', to: '#a9d3b1', shape: '#e48fb0' },
  { alt: 'Christmas tree with ornaments', from: '#f6d6d9', to: '#2f6b4a', shape: '#f6d6d9' },
  { alt: 'Sunny summer patio', from: '#fdf0c2', to: '#6cc4c8', shape: '#f0b429' },
];

/** Inline SVG placeholder. Informative: role=img + accessible name. Decorative: hidden from assistive technology. */
function Art({ alt, from, to, shape, id, width = 400, height = 240 }: {
  alt?: string;
  from: string;
  to: string;
  shape: string;
  id: string;
  width?: number;
  height?: number;
}) {
  const a11y = alt ? { role: 'img' as const, 'aria-label': alt } : { 'aria-hidden': true as const, focusable: 'false' as const };
  return (
    <svg className="art" {...a11y} viewBox="0 0 400 240" width={width} height={height} preserveAspectRatio="xMidYMid slice">
      <defs>
        <linearGradient id={id} x1="0" y1="0" x2="1" y2="1">
          <stop offset="0" stopColor={from} />
          <stop offset="1" stopColor={to} />
        </linearGradient>
      </defs>
      <rect width="400" height="240" fill={`url(#${id})`} />
      <circle cx="200" cy="125" r="62" fill={shape} />
      {alt && <title>{alt}</title>}
    </svg>
  );
}

/** SCR-062 Design system (states: default, states). */
export function DesignSystem({ state = 'default' }: { state?: DesignSystemState }) {
  if (state === 'states') {
    return (
      <section data-state="states" aria-label="Design system: states state">
        <h1>Standard states</h1>
        <h2>Loading</h2>
        <div role="status" aria-live="polite" aria-busy="true">
          <p className="muted">Loading items...</p>
          <div className="skeleton" style={{ height: 28, width: '60%' }} />
          <div className="skeleton" style={{ height: 120 }} />
        </div>
        <h2>Empty</h2>
        <div className="empty">
          <Art id="ds-empty" from="#fde4ec" to="#a9d3b1" shape="#e48fb0" width={160} height={96} />
          <h2>Nothing here yet</h2>
          <p className="muted">Empty states say what is missing and offer the next action.</p>
          <button type="button" className="btn">Primary action</button>
        </div>
        <h2>Error</h2>
        <div className="alert error" role="alert">
          <div>
            <strong>Something went wrong.</strong> Errors say what happened and how to recover.
            <p style={{ margin: '.5rem 0 0' }}>
              <button type="button" className="btn small secondary">Try again</button>
            </p>
          </div>
        </div>
        <h2>Success</h2>
        <div className="alert success" role="status">Saved.</div>
        <h2>Disabled and blocked</h2>
        <button className="btn" type="button" disabled>Pay now</button>
      </section>
    );
  }
  return (
    <section data-state="default" aria-label="Design system: default state">
      <h1>SPARK design system</h1>
      <p className="muted">
        Warm, festive, premium home-lifestyle look with a seasonal accent per collection. Mobile-first and fully
        responsive (phone, tablet, desktop). Tokens live in <code>tokens.css</code>; component styles in{' '}
        <code>app.css</code>.
      </p>
      <h2>Seasonal accents</h2>
      <div className="swatches">
        {SEASON_SWATCHES.map((s) => (
          <div key={s.name} className="swatch" style={{ background: s.hex, color: '#fff' }}>
            <strong>{s.name}</strong><br />{s.hex}<br />{s.note}<br />White text: 4.5:1 or better
          </div>
        ))}
      </div>
      <h2 style={{ marginTop: '2rem' }}>Neutrals and status</h2>
      <div className="swatches">
        {NEUTRAL_SWATCHES.map((s) => (
          <div key={s.name} className="swatch" style={{ background: s.hex, color: s.dark ? '#2b2320' : '#fff' }}>
            <strong>{s.name}</strong><br />{s.hex}
          </div>
        ))}
      </div>
      <h2 style={{ marginTop: '2rem' }}>Type</h2>
      <div className="card">
        <p style={{ fontFamily: 'var(--font-display)', fontSize: 'var(--fs-2xl)', margin: 0 }}>Display 34 - Georgia headings</p>
        <p style={{ fontSize: 'var(--fs-lg)', margin: '.5rem 0' }}>Large 20 - Segoe UI body</p>
        <p>Body 16 / 1.5. Prices use tabular numerals: <span className="price">$2,316.55</span></p>
        <p className="small muted">Small 13 / helper text</p>
      </div>
      <h2 style={{ marginTop: '2rem' }}>Spacing, shape and breakpoints</h2>
      <p>
        Spacing scale: 4, 8, 12, 16, 24, 32, 48 px. Radius 6 / 12 / 20 px. Breakpoints:{' '}
        <strong>360-767 phone (default)</strong>, <strong>768 tablet</strong>, <strong>1100 desktop</strong>. Minimum
        tap target 44 px. No horizontal scrolling at 360, 768 and 1280 px.
      </p>
      <h2 style={{ marginTop: '2rem' }}>Buttons and controls</h2>
      <div className="card stack">
        <div className="row">
          <button className="btn" type="button">Primary</button>
          <button className="btn secondary" type="button">Secondary</button>
          <button className="btn danger" type="button">Danger</button>
          <button className="btn ghost" type="button">Ghost</button>
          <button className="btn" type="button" disabled>Disabled</button>
        </div>
        <div className="row">
          <span className="tag">Default</span> <span className="tag success">Success</span>{' '}
          <span className="tag warning">Warning</span> <span className="tag danger">Danger</span>{' '}
          <span className="tag info">Info</span> <span className="tag gold">Gold</span>
        </div>
        <div className="grid cols-2">
          <Field id="ds-a" name="ds-a" label="Text field" defaultValue="Label above, never placeholder-only" hint="Helper text" />
          <Field id="ds-b" name="ds-b" label="Field with error" defaultValue="bad" error="Error text explains how to fix it." />
        </div>
        <label className="check" htmlFor="ds-c">
          <input type="checkbox" id="ds-c" name="ds-c" defaultChecked />
          <span>Checkbox with a visible 22 px box</span>
        </label>
      </div>
      <h2 style={{ marginTop: '2rem' }}>Messages</h2>
      <div className="alert info" role="status">Info message</div>
      <div className="alert success" role="status">Success message</div>
      <div className="alert warning" role="status">Warning message</div>
      <div className="alert error" role="alert">Error message (role=alert)</div>
      <h2 style={{ marginTop: '2rem' }}>Image placeholders</h2>
      <div className="grid cols-4">
        {ARTS.map((a, i) => (
          <Art key={a.alt} id={`ds-art-${i}`} {...a} />
        ))}
      </div>
      <p className="small muted">
        Inline SVG placeholders. Informative images carry alt text (role="img" + aria-label); decorative ones are aria-hidden.
      </p>
      <h2 style={{ marginTop: '2rem' }}>Accessibility rules</h2>
      <ul>
        <li>Landmarks: header, nav (labelled), one main, footer. A skip link is first.</li>
        <li>Every control has a visible label; errors are announced (role=alert) and linked with aria-describedby.</li>
        <li>Visible focus ring (3 px) on every interactive element; keyboard reachable in logical order.</li>
        <li>Colour is never the only signal (status uses text and tags).</li>
        <li>Respects reduced motion.</li>
      </ul>
    </section>
  );
}
