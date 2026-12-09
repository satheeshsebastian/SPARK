import { render, screen } from '@testing-library/react';
import userEvent from '@testing-library/user-event';
import { MemoryRouter, Route, Routes } from 'react-router-dom';
import { describe, expect, it, vi } from 'vitest';
import { ItemEdit } from './ItemEdit';
import type { ItemsApi } from './Items';

const wreath = { id: 'i1', sku: 'WREATH-01', name: 'Wreath', category: 'Door', unit: 'each', description: 'Door wreath', imageUrl: 'https://a.example/w.jpg', imageAlt: 'Pine wreath', active: true, version: 1 };

const makeApi = (over: Partial<ItemsApi> = {}): ItemsApi => ({
  load: vi.fn(),
  get: vi.fn().mockResolvedValue({ kind: 'ok', item: wreath }),
  create: vi.fn().mockResolvedValue({ kind: 'ok', item: { ...wreath, id: 'n1', version: 1 } }),
  update: vi.fn().mockResolvedValue({ kind: 'ok', item: { ...wreath, name: 'Big wreath', version: 2 } }),
  ...over,
});

const show = (api: ItemsApi, at = '/admin/items/i1') =>
  render(
    <MemoryRouter initialEntries={[at]}>
      <Routes>
        <Route path="/admin/items/new" element={<ItemEdit api={api} />} />
        <Route path="/admin/items/:id" element={<ItemEdit api={api} />} />
      </Routes>
    </MemoryRouter>,
  );

describe('ItemEdit (SCR-052)', () => {
  it('loads the item into the form and saves a new version', async () => {
    const user = userEvent.setup();
    const api = makeApi();
    show(api);
    expect(screen.getByRole('status')).toHaveAttribute('aria-busy', 'true');
    expect(await screen.findByRole('heading', { name: 'Edit catalog item: Wreath' })).toBeInTheDocument();
    expect(screen.getByLabelText('SKU')).toHaveValue('WREATH-01');
    expect(screen.getByLabelText('Image alt text')).toHaveValue('Pine wreath');

    await user.clear(screen.getByLabelText('Name'));
    await user.type(screen.getByLabelText('Name'), 'Big wreath');
    await user.selectOptions(screen.getByLabelText('Category'), 'Seasonal');
    await user.click(screen.getByRole('button', { name: 'Save item' }));

    expect(await screen.findByText(/Saved as version 2/)).toBeInTheDocument();
    expect(api.update).toHaveBeenCalledWith('i1', expect.objectContaining({ name: 'Big wreath', category: 'Seasonal', sku: 'WREATH-01', active: true }));
    expect(screen.getByRole('link', { name: 'Back to items' })).toHaveAttribute('href', '/admin/items');
    expect(screen.getByRole('link', { name: /Tiers, room types/ })).toHaveAttribute('href', '/admin/tiers');
  });

  it('creates a new item on /new without an active checkbox', async () => {
    const user = userEvent.setup();
    const api = makeApi();
    show(api, '/admin/items/new');
    expect(screen.getByRole('heading', { name: 'New catalog item' })).toBeInTheDocument();
    expect(screen.queryByLabelText(/Active/)).not.toBeInTheDocument();
    await user.type(screen.getByLabelText('SKU'), 'GARLAND-1');
    await user.type(screen.getByLabelText('Name'), 'Garland');
    await user.type(screen.getByLabelText('Unit'), 'metre');
    await user.click(screen.getByRole('button', { name: 'Save item' }));
    expect(await screen.findByText(/Saved as version/)).toBeInTheDocument();
    expect(api.create).toHaveBeenCalledWith(expect.objectContaining({ sku: 'GARLAND-1', unit: 'metre' }));
  });

  it('shows SKU_EXISTS next to the SKU field', async () => {
    const user = userEvent.setup();
    show(makeApi({ create: vi.fn().mockResolvedValue({ kind: 'skuExists' }) }), '/admin/items/new');
    await user.click(screen.getByRole('button', { name: 'Save item' }));
    expect(await screen.findByText('An item with this SKU already exists.')).toBeInTheDocument();
    expect(screen.getByLabelText('SKU')).toHaveAttribute('aria-invalid', 'true');
    expect(screen.getByRole('alert')).toHaveTextContent('Check the highlighted fields.');
  });

  it('shows field errors from validation', async () => {
    const user = userEvent.setup();
    show(makeApi({ create: vi.fn().mockResolvedValue({ kind: 'invalid', errors: { name: 'Name is required.', imageAlt: 'Alt text is required when an image is set.' } }) }), '/admin/items/new');
    await user.click(screen.getByRole('button', { name: 'Save item' }));
    expect(await screen.findByText('Name is required.')).toBeInTheDocument();
    expect(screen.getByLabelText('Image alt text')).toHaveAttribute('aria-invalid', 'true');
  });

  it('lists the packages when retiring is blocked (ITEM_IN_USE) and keeps the item active', async () => {
    const user = userEvent.setup();
    const api = makeApi({ update: vi.fn().mockResolvedValue({ kind: 'inUse', packages: [{ id: 'p1', name: 'Classic Holiday' }] }) });
    show(api);
    await screen.findByRole('heading', { name: /Edit catalog item/ });
    await user.click(screen.getByLabelText(/Active/));
    expect(screen.getByLabelText(/Active/)).not.toBeChecked();
    await user.click(screen.getByRole('button', { name: 'Save item' }));
    expect(await screen.findByRole('alert')).toHaveTextContent(/ITEM_IN_USE.*Classic Holiday/);
    expect(screen.getByLabelText(/Active/)).toBeChecked();
    expect(api.update).toHaveBeenCalledWith('i1', expect.objectContaining({ active: false }));
  });

  it('shows a retry message when saving throws', async () => {
    const user = userEvent.setup();
    show(makeApi({ create: vi.fn().mockRejectedValue(new Error('x')) }), '/admin/items/new');
    await user.click(screen.getByRole('button', { name: 'Save item' }));
    expect(await screen.findByRole('alert')).toHaveTextContent('We could not save the item.');
  });

  it.each([
    ['notfound', 'This item no longer exists.'],
    ['forbidden', 'Only a Central Admin'],
    ['unauthenticated', 'Sign in to manage catalog items.'],
  ])('shows the error state when loading returns %s', async (kind, text) => {
    show(makeApi({ get: vi.fn().mockResolvedValue({ kind }) }));
    expect(await screen.findByRole('alert')).toHaveTextContent(text);
    expect(screen.getByRole('link', { name: 'Back to items' })).toBeInTheDocument();
  });

  it('shows the error state when loading throws, and when a save finds the item gone or forbidden', async () => {
    const user = userEvent.setup();
    const { unmount } = show(makeApi({ get: vi.fn().mockRejectedValue(new Error('x')) }));
    expect(await screen.findByRole('alert')).toHaveTextContent('Could not load the item.');
    unmount();
    show(makeApi({ update: vi.fn().mockResolvedValue({ kind: 'forbidden' }) }));
    await screen.findByRole('heading', { name: /Edit catalog item/ });
    await user.click(screen.getByRole('button', { name: 'Save item' }));
    expect(await screen.findByRole('alert')).toHaveTextContent('Only a Central Admin');
  });
});
