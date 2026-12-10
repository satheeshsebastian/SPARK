import { Fragment, useEffect, useState } from 'react';
import { Navigate, NavLink, Outlet, Route, Routes, useLocation } from 'react-router-dom';
import { CustomerLayout, type Season } from './components/SiteHeader';
import { Errors } from './pages/Errors';
import { defaultCartApi } from './pages/Cart';
import { routes as defaultRoutes, type RouteDef } from './routes/registry';

const SECTION_ORDER = ['Overview', 'Operations', 'Locations', 'Package catalog', 'Pricing and access'];

const isStaffPath = (p: string) => p === '/admin' || p.startsWith('/admin/');

/** Customer shell: SiteHeader (main nav, season look, cart), one main landmark and footer (prototype chrome). */
function CustomerShell() {
  const location = useLocation();
  const [season, setSeason] = useState<Season>('fall');
  const [cartCount, setCartCount] = useState(0);

  useEffect(() => {
    document.body.dataset.theme = season;
    return () => {
      delete document.body.dataset.theme;
    };
  }, [season]);

  useEffect(() => {
    let live = true;
    defaultCartApi.load('home').then(
      (c) => live && setCartCount(c.lineCount),
      () => live && setCartCount(0),
    );
    return () => {
      live = false;
    };
  }, [location.pathname]);

  return <CustomerLayout cartCount={cartCount} season={season} onSeasonChange={setSeason} />;
}

/** Staff shell: staff header and side navigation for /admin pages (data-theme admin). */
function StaffShell({ navItems }: { navItems: RouteDef[] }) {
  useEffect(() => {
    document.body.dataset.theme = 'admin';
    return () => {
      delete document.body.dataset.theme;
    };
  }, []);
  const sections = [...new Set(navItems.map((r) => r.nav!.section))].sort(
    (a, b) => (SECTION_ORDER.indexOf(a) + 1 || 99) - (SECTION_ORDER.indexOf(b) + 1 || 99),
  );
  return (
    <>
      <a className="skip-link" href="#main">Skip to main content</a>
      <header className="site-header">
        <div className="inner">
          <span className="brand">
            <svg className="logo" viewBox="0 0 32 32" aria-hidden="true" focusable="false">
              <circle cx="16" cy="16" r="15" fill="currentColor" opacity=".15" />
              <polygon points="16,3 19,12 29,12 21,18 24,28 16,22 8,28 11,18 3,12 13,12" fill="#b8893a" />
            </svg>
            SPARK staff
          </span>
        </div>
      </header>
      <main id="main" tabIndex={-1}>
        <div className="admin-shell">
          <nav className="side-nav" aria-label="Staff sections">
            {sections.map((s) => (
              <Fragment key={s}>
                <h2>{s}</h2>
                <ul>
                  {navItems
                    .filter((r) => r.nav!.section === s)
                    .sort((a, b) => (a.nav!.order ?? 50) - (b.nav!.order ?? 50))
                    .map((r) => (
                      <li key={r.path}>
                        <NavLink to={r.path}>{r.nav!.label}</NavLink>
                      </li>
                    ))}
                </ul>
              </Fragment>
            ))}
          </nav>
          <div>
            <Outlet />
          </div>
        </div>
      </main>
    </>
  );
}

export function App({ routes = defaultRoutes }: { routes?: RouteDef[] }) {
  const navItems = routes.filter((r) => r.nav);
  const staffRoutes = routes.filter((r) => isStaffPath(r.path));
  const customerRoutes = routes.filter((r) => !isStaffPath(r.path));

  return (
    <Routes>
      <Route element={<StaffShell navItems={navItems} />}>
        {staffRoutes.map((r) => (
          <Route key={r.path} path={r.path} element={r.element} />
        ))}
      </Route>
      <Route element={<CustomerShell />}>
        <Route path="/" element={<Navigate to="/home" replace />} />
        {customerRoutes.map((r) => (
          <Route key={r.path} path={r.path} element={r.element} />
        ))}
        <Route path="*" element={<Errors kind="notfound" />} />
      </Route>
    </Routes>
  );
}
