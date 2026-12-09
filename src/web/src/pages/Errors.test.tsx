import { fireEvent, render, screen } from '@testing-library/react';
import { MemoryRouter } from 'react-router-dom';
import { describe, expect, it, vi } from 'vitest';
import { Errors, type ErrorKind } from './Errors';

const show = (kind: ErrorKind, extra: { referenceId?: string; onRetry?: () => void } = {}) =>
  render(<MemoryRouter><Errors kind={kind} {...extra} /></MemoryRouter>);

describe('Errors (SCR-036)', () => {
  it('notfound: heading and link to storefront', () => {
    show('notfound');
    expect(screen.getByRole('heading', { level: 1, name: 'Page not found (404)' })).toBeInTheDocument();
    expect(screen.getByRole('link', { name: 'Go to storefront' })).toBeInTheDocument();
  });

  it('is the default state', () => {
    render(<MemoryRouter><Errors /></MemoryRouter>);
    expect(screen.getByRole('heading', { name: /404/ })).toBeInTheDocument();
  });

  it('forbidden: explains staff-only area with a way back', () => {
    show('forbidden');
    expect(screen.getByRole('heading', { name: 'You do not have access (403)' })).toBeInTheDocument();
    expect(screen.getByRole('link', { name: 'Back to your home' })).toHaveAttribute('href', '/home');
  });

  it('servererror: shows reference id only when provided and retries', () => {
    const onRetry = vi.fn();
    const { unmount } = show('servererror', { referenceId: '7F3A-2291', onRetry });
    expect(screen.getByText(/Reference ID: 7F3A-2291\./)).toBeInTheDocument();
    fireEvent.click(screen.getByRole('button', { name: 'Try again' }));
    expect(onRetry).toHaveBeenCalledTimes(1);
    unmount();
    show('servererror');
    expect(screen.queryByText(/Reference ID/)).toBeNull();
  });

  it('offline: tells the user input is kept and offers retry', () => {
    const onRetry = vi.fn();
    show('offline', { onRetry });
    expect(screen.getByRole('heading', { name: 'You are offline' })).toBeInTheDocument();
    expect(screen.getByText(/kept on this device/)).toBeInTheDocument();
    fireEvent.click(screen.getByRole('button', { name: 'Retry' }));
    expect(onRetry).toHaveBeenCalled();
  });

  it('exposes a labelled region per state and a single h1 (AC-099)', () => {
    show('offline');
    expect(screen.getByRole('region', { name: 'Error and system pages: offline state' })).toBeInTheDocument();
    expect(screen.getAllByRole('heading', { level: 1 })).toHaveLength(1);
  });
});
