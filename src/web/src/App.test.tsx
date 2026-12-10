import { render, screen } from '@testing-library/react';
import { MemoryRouter } from 'react-router-dom';
import { afterEach, describe, expect, it, vi } from 'vitest';
import { App } from './App';
import type { RouteDef } from './routes/registry';

const routes: RouteDef[] = [
  { path: '/home', element: <h1>Customer home</h1> },
  { path: '/admin/status', element: <h1>Status page</h1>, nav: { section: 'Overview', label: 'System status' } },
];

function renderAt(path: string) {
  vi.stubGlobal('fetch', vi.fn(() => Promise.resolve(new Response('{}', { status: 401 }))));
  return render(
    <MemoryRouter initialEntries={[path]}>
      <App routes={routes} />
    </MemoryRouter>,
  );
}

afterEach(() => vi.unstubAllGlobals());

describe('App shells', () => {
  it('renders customer routes in the customer layout with main nav, season look and footer', async () => {
    renderAt('/home');
    expect(await screen.findByRole('heading', { name: 'Customer home' })).toBeInTheDocument();
    expect(screen.getByRole('navigation', { name: 'Main' })).toBeInTheDocument();
    expect(screen.getByLabelText('Season look')).toBeInTheDocument();
    expect(screen.queryByRole('navigation', { name: 'Staff sections' })).not.toBeInTheDocument();
    expect(screen.getByRole('contentinfo')).toBeInTheDocument();
  });

  it('sends / to /home', async () => {
    renderAt('/');
    expect(await screen.findByRole('heading', { name: 'Customer home' })).toBeInTheDocument();
  });

  it('renders /admin routes in the staff shell, not the customer chrome', async () => {
    renderAt('/admin/status');
    expect(await screen.findByRole('heading', { name: 'Status page' })).toBeInTheDocument();
    expect(screen.getByRole('navigation', { name: 'Staff sections' })).toBeInTheDocument();
    expect(screen.queryByRole('navigation', { name: 'Main' })).not.toBeInTheDocument();
  });

  it('shows a real 404 page for unknown paths', async () => {
    renderAt('/nowhere');
    expect(await screen.findByRole('heading', { name: /Page not found/ })).toBeInTheDocument();
    expect(screen.getByRole('navigation', { name: 'Main' })).toBeInTheDocument();
  });
});
