import { NavLink, Outlet } from 'react-router-dom';

export type Season = 'fall' | 'spring' | 'christmas' | 'summer';
export const SEASONS: { value: Season; label: string }[] = [
  { value: 'fall', label: 'Fall' },
  { value: 'spring', label: 'Spring' },
  { value: 'christmas', label: 'Christmas' },
  { value: 'summer', label: 'Summer' },
];

export interface NavLinkDef {
  to: string;
  label: string;
}

export const CUSTOMER_NAV: NavLinkDef[] = [
  { to: '/home', label: 'Home' },
  { to: '/packages', label: 'Packages' },
  { to: '/gallery', label: 'Gallery' },
  { to: '/plan-builder', label: 'Plan builder' },
  { to: '/gift', label: 'Gifts' },
  { to: '/orders', label: 'Orders' },
  { to: '/loyalty', label: 'Loyalty' },
  { to: '/assistant', label: 'Assistant' },
  { to: '/account/profile', label: 'Account' },
];

export interface SiteHeaderProps {
  nav?: NavLinkDef[];
  cartCount?: number;
  season?: Season;
  onSeasonChange?: (s: Season) => void;
}

/** Customer site header: labelled main navigation, optional season selector and cart link. */
export function SiteHeader({ nav = CUSTOMER_NAV, cartCount, season = 'fall', onSeasonChange }: SiteHeaderProps) {
  return (
    <header className="site-header">
      <div className="inner">
        <NavLink className="brand" to="/home">
          <svg className="logo" viewBox="0 0 32 32" aria-hidden="true" focusable="false">
            <circle cx="16" cy="16" r="15" fill="currentColor" opacity=".15" />
            <polygon points="16,3 19,12 29,12 21,18 24,28 16,22 8,28 11,18 3,12 13,12" fill="#b8893a" />
          </svg>
          SPARK
        </NavLink>
        <nav aria-label="Main">
          <ul className="nav">
            {nav.map((n) => (
              <li key={n.to}>
                <NavLink to={n.to}>{n.label}</NavLink>
              </li>
            ))}
          </ul>
        </nav>
        <div className="header-tools">
          {onSeasonChange && (
            <>
              <label className="small" htmlFor="theme-select">
                Season look
              </label>
              <select id="theme-select" value={season} onChange={(e) => onSeasonChange(e.target.value as Season)}>
                {SEASONS.map((s) => (
                  <option key={s.value} value={s.value}>
                    {s.label}
                  </option>
                ))}
              </select>
            </>
          )}
          {cartCount !== undefined && (
            <NavLink to="/cart" className="btn small secondary" aria-label={`Cart, ${cartCount} items`}>
              Cart <span className="badge-cart">{cartCount}</span>
            </NavLink>
          )}
        </div>
      </div>
    </header>
  );
}

/** Customer shell for later pages: skip link, header, one main landmark (routed content via Outlet) and footer. */
export function CustomerLayout(props: SiteHeaderProps) {
  return (
    <>
      <a className="skip-link" href="#main">
        Skip to main content
      </a>
      <SiteHeader {...props} />
      <main id="main" tabIndex={-1}>
        <Outlet />
      </main>
      <footer className="footer">SPARK seasonal packages.</footer>
    </>
  );
}
