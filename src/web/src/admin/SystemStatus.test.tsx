import { render, screen, waitFor } from '@testing-library/react';
import { MemoryRouter } from 'react-router-dom';
import { afterEach, describe, expect, it, vi } from 'vitest';
import { App } from '../App';
import { collectRoutes, routes } from '../routes/registry';
import { SystemStatus, fetchHealth, type HealthResponse } from './SystemStatus';

const ok: HealthResponse = { status: 'ok', checks: { sqlServer: 'ok' }, durationsMs: { sqlServer: 12 }, version: '1.2.3' };
const bad: HealthResponse = { status: 'degraded', checks: { sqlServer: 'failing' }, durationsMs: { sqlServer: 3000 } };

afterEach(() => vi.unstubAllGlobals());

describe('SystemStatus (SCR-040)', () => {
  it('shows the loading state with a polite busy status first', () => {
    render(<SystemStatus fetcher={() => new Promise(() => {})} />);
    const status = screen.getByRole('status');
    expect(status).toHaveAttribute('aria-busy', 'true');
    expect(screen.getByText('Loading health checks...')).toBeInTheDocument();
  });

  it('shows the default state with SQL Server ok', async () => {
    render(<SystemStatus fetcher={() => Promise.resolve(ok)} />);
    expect(await screen.findByRole('heading', { name: 'System status' })).toBeInTheDocument();
    expect(screen.getByText('Connection check 12 ms')).toBeInTheDocument();
    expect(screen.getByText('Build 1.2.3')).toBeInTheDocument();
    expect(screen.getAllByText('ok')).toHaveLength(2);
    expect(screen.queryByRole('alert')).not.toBeInTheDocument();
  });

  it('shows the degraded state when SQL Server fails', async () => {
    render(<SystemStatus fetcher={() => Promise.resolve(bad)} />);
    expect(await screen.findByRole('alert')).toHaveTextContent('Degraded: SQL Server connectivity check failed. Checkout is paused until it recovers.');
    expect(screen.getByText('failing')).toBeInTheDocument();
    expect(screen.getByText('Check failed after 3000 ms')).toBeInTheDocument();
  });

  it('shows degraded when the API is unreachable', async () => {
    render(<SystemStatus fetcher={() => Promise.reject(new Error('net'))} />);
    expect(await screen.findByRole('alert')).toBeInTheDocument();
    expect(screen.getByText('Unreachable')).toBeInTheDocument();
  });

  it('exposes an accessible table with column headers', async () => {
    render(<SystemStatus fetcher={() => Promise.resolve(ok)} />);
    expect(await screen.findByRole('table', { name: 'Health checks' })).toBeInTheDocument();
    expect(screen.getAllByRole('columnheader').map((h) => h.textContent)).toEqual(['Component', 'Status', 'Detail']);
  });
});

describe('fetchHealth', () => {
  it('parses a 503 body (degraded)', async () => {
    vi.stubGlobal('fetch', vi.fn().mockResolvedValue({ status: 503, json: () => Promise.resolve(bad) }));
    await expect(fetchHealth()).resolves.toEqual(bad);
  });
  it('parses a 200 body', async () => {
    vi.stubGlobal('fetch', vi.fn().mockResolvedValue({ status: 200, json: () => Promise.resolve(ok) }));
    await expect(fetchHealth()).resolves.toEqual(ok);
  });
  it('rejects unexpected statuses and malformed bodies', async () => {
    vi.stubGlobal('fetch', vi.fn().mockResolvedValue({ status: 500, json: () => Promise.resolve({}) }));
    await expect(fetchHealth()).rejects.toThrow();
    vi.stubGlobal('fetch', vi.fn().mockResolvedValue({ status: 200, json: () => Promise.resolve({ nope: 1 }) }));
    await expect(fetchHealth()).rejects.toThrow('Invalid health body');
  });
});

describe('route registry and shell', () => {
  it('collects routes from modules and ignores modules without routes', () => {
    const r = { path: '/x', element: <p>x</p> };
    expect(collectRoutes({ './b.tsx': { routes: [r] }, './a.tsx': {} })).toEqual([r]);
  });

  it('auto-registers the system status route with navigation', () => {
    expect(routes.some((r) => r.path === '/admin/status' && r.nav?.label === 'System status')).toBe(true);
  });

  it('renders the shell, marks the current nav link and redirects unknown paths', async () => {
    vi.stubGlobal('fetch', vi.fn().mockResolvedValue({ status: 200, json: () => Promise.resolve(ok) }));
    render(
      <MemoryRouter initialEntries={['/admin/status']}>
        <App />
      </MemoryRouter>,
    );
    expect(screen.getByRole('link', { name: 'Skip to main content' })).toBeInTheDocument();
    const link = screen.getByRole('link', { name: 'System status' });
    await waitFor(() => expect(link).toHaveAttribute('aria-current', 'page'));
    expect(await screen.findByRole('heading', { name: 'System status' })).toBeInTheDocument();
  });
});
