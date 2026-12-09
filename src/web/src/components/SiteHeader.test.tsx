import { fireEvent, render, screen } from '@testing-library/react';
import { MemoryRouter, Route, Routes } from 'react-router-dom';
import { describe, expect, it, vi } from 'vitest';
import { CUSTOMER_NAV, CustomerLayout, SiteHeader } from './SiteHeader';

describe('SiteHeader', () => {
  it('renders a labelled main navigation with every customer link, keyboard reachable (AC-099)', () => {
    render(<MemoryRouter><SiteHeader /></MemoryRouter>);
    const nav = screen.getByRole('navigation', { name: 'Main' });
    expect(nav.querySelectorAll('a')).toHaveLength(CUSTOMER_NAV.length);
    expect(screen.getByRole('link', { name: 'Packages' })).toHaveAttribute('href', '/packages');
  });

  it('hides the decorative logo from assistive technology (AC-100)', () => {
    const { container } = render(<MemoryRouter><SiteHeader /></MemoryRouter>);
    expect(container.querySelector('svg.logo')).toHaveAttribute('aria-hidden', 'true');
  });

  it('offers a labelled season selector for all four collections (AC-101)', () => {
    const onChange = vi.fn();
    render(<MemoryRouter><SiteHeader onSeasonChange={onChange} /></MemoryRouter>);
    const select = screen.getByLabelText('Season look');
    expect(Array.from(select.querySelectorAll('option')).map((o) => o.textContent)).toEqual([
      'Fall', 'Spring', 'Christmas', 'Summer',
    ]);
    fireEvent.change(select, { target: { value: 'christmas' } });
    expect(onChange).toHaveBeenCalledWith('christmas');
  });

  it('omits the season selector and cart when not requested, shows an accessible cart name otherwise', () => {
    const { rerender } = render(<MemoryRouter><SiteHeader /></MemoryRouter>);
    expect(screen.queryByLabelText('Season look')).toBeNull();
    expect(screen.queryByRole('link', { name: /Cart/ })).toBeNull();
    rerender(<MemoryRouter><SiteHeader cartCount={3} /></MemoryRouter>);
    expect(screen.getByRole('link', { name: 'Cart, 3 items' })).toHaveAttribute('href', '/cart');
  });
});

describe('CustomerLayout', () => {
  it('provides a first skip link, one main landmark and routed content (AC-098, AC-099)', () => {
    render(
      <MemoryRouter initialEntries={['/home']}>
        <Routes>
          <Route element={<CustomerLayout />}>
            <Route path="/home" element={<h1>Welcome</h1>} />
          </Route>
        </Routes>
      </MemoryRouter>,
    );
    expect(screen.getAllByRole('link')[0]).toHaveAttribute('href', '#main');
    expect(screen.getAllByRole('main')).toHaveLength(1);
    expect(screen.getByRole('main')).toContainElement(screen.getByRole('heading', { name: 'Welcome' }));
    expect(screen.getByRole('contentinfo')).toBeInTheDocument();
  });
});
