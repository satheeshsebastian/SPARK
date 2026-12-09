import { render, screen, waitFor } from '@testing-library/react';
import userEvent from '@testing-library/user-event';
import { MemoryRouter, Route, Routes } from 'react-router-dom';
import { describe, expect, it, vi } from 'vitest';
import { GiftRedeem, GiftLinkError, RedeemRejected, formatServiceDate, type GiftRedeemApi, type GiftRedeemView } from './GiftRedeem';

const gift: GiftRedeemView = {
  senderName: 'Jordan Rivera',
  recipientName: 'Priya',
  packageName: 'Spring Signature',
  season: 'Spring',
  year: 2027,
  scope: 'BOTH',
  tier: 'Signature',
  rooms: 2,
  message: 'Happy housewarming!',
  needsRoomTypes: true,
  roomTypes: [{ id: 'r1', name: 'Living room' }, { id: 'r2', name: 'Kitchen' }],
  serviceArea: null,
};
const served = { ...gift, serviceArea: { serviceable: true, locationName: 'Atlanta', dates: ['2027-04-03', '2027-04-05'] } };
const unserved = { ...gift, serviceArea: { serviceable: false, locationName: null, dates: [] } };

function api(over: Partial<GiftRedeemApi> = {}): GiftRedeemApi {
  return {
    open: vi.fn((_t: string, zip?: string) => Promise.resolve(zip === '30309' ? served : zip ? unserved : gift)),
    redeem: vi.fn(() => Promise.resolve({ serviceDate: '2027-04-03', locationName: 'Atlanta' })),
    ...over,
  };
}

function setup(a: GiftRedeemApi) {
  render(
    <MemoryRouter initialEntries={['/gift/redeem/tok123']}>
      <Routes>
        <Route path="/gift/redeem/:token" element={<GiftRedeem api={a} />} />
        <Route path="/register" element={<h1>Register page</h1>} />
      </Routes>
    </MemoryRouter>,
  );
}

async function fillAddress(zip = '30309') {
  await userEvent.type(await screen.findByLabelText(/Service address/), '1200 Peachtree St NE');
  await userEvent.type(screen.getByLabelText('City'), 'Atlanta');
  await userEvent.type(screen.getByLabelText('ZIP'), zip);
}

describe('GiftRedeem', () => {
  it('shows the loading state, then the gift with its message', async () => {
    setup(api());

    expect(screen.getByRole('region', { name: 'Redeem a gift: loading state' })).toBeInTheDocument();
    expect(await screen.findByRole('heading', { name: 'Priya, you received a gift!' })).toBeInTheDocument();
    expect(screen.getByText('Spring Signature')).toBeInTheDocument();
    expect(screen.getByText(/Happy housewarming!/)).toBeInTheDocument();
    expect(screen.getByText(/From Jordan/)).toBeInTheDocument();
  });

  it('AC-075: books the gift with the address, room types and chosen date', async () => {
    const a = api();
    setup(a);
    await fillAddress();

    expect(await screen.findByText('Serviceable')).toBeInTheDocument();
    await userEvent.selectOptions(screen.getByLabelText('Room 1'), 'r1');
    await userEvent.selectOptions(screen.getByLabelText('Room 2'), 'r2');
    await userEvent.selectOptions(screen.getByLabelText(/Available dates/), '2027-04-05');
    await userEvent.click(screen.getByRole('button', { name: 'Book my gift' }));

    expect(a.redeem).toHaveBeenCalledWith('tok123', {
      address: { street: '1200 Peachtree St NE', city: 'Atlanta', zip: '30309' },
      roomTypes: ['r1', 'r2'],
      date: '2027-04-05',
    });
    expect(await screen.findByText(/Booked! Sat, Apr 3, 2027/)).toBeInTheDocument();
    expect(screen.getByRole('link', { name: 'Create an account to track it' })).toBeInTheDocument();
  });

  it('AC-075: asks for a room type for every room before booking', async () => {
    const a = api();
    setup(a);
    await fillAddress();
    await screen.findByText('Serviceable');

    await userEvent.click(screen.getByRole('button', { name: 'Book my gift' }));

    expect(await screen.findByText('Choose a room type for every room.')).toBeInTheDocument();
    expect(a.redeem).not.toHaveBeenCalled();
  });

  it('AC-075: asks for the address before booking', async () => {
    const a = api();
    setup(a);
    await screen.findByRole('heading', { name: /you received a gift/ });

    await userEvent.click(screen.getByRole('button', { name: 'Book my gift' }));

    expect(screen.getByText('Enter the service street address.')).toBeInTheDocument();
    expect(screen.getByText('Enter a US ZIP code.')).toBeInTheDocument();
    expect(a.redeem).not.toHaveBeenCalled();
  });

  it('outofarea: warns that the address is outside the service areas and offers no date', async () => {
    const a = api();
    setup(a);
    await fillAddress('99999');

    expect(await screen.findByText(/outside our service areas/)).toBeInTheDocument();
    expect(screen.queryByLabelText(/Available dates/)).not.toBeInTheDocument();
    expect(screen.getByRole('button', { name: 'Book my gift' })).toBeDisabled();
    expect(a.redeem).not.toHaveBeenCalled();
  });

  it('shows the server refusal when the date is no longer free', async () => {
    const a = api({ redeem: vi.fn(() => Promise.reject(new RedeemRejected('That date is not available. Choose another date.', 'DATE_UNAVAILABLE'))) });
    setup(a);
    await fillAddress();
    await screen.findByText('Serviceable');
    await userEvent.selectOptions(screen.getByLabelText('Room 1'), 'r1');
    await userEvent.selectOptions(screen.getByLabelText('Room 2'), 'r2');

    await userEvent.click(screen.getByRole('button', { name: 'Book my gift' }));

    expect(await screen.findByText('That date is not available. Choose another date.')).toBeInTheDocument();
  });

  it('AC-076: shows an error and no form for an invalid, expired or redeemed link', async () => {
    setup(api({ open: vi.fn(() => Promise.reject(new GiftLinkError())) }));

    expect(await screen.findByRole('heading', { name: 'This gift link cannot be used' })).toBeInTheDocument();
    expect(screen.getByRole('alert')).toHaveTextContent('The link is invalid, expired or already redeemed. No booking was created.');
    expect(screen.queryByRole('button', { name: 'Book my gift' })).not.toBeInTheDocument();
  });

  it('AC-076: switches to the error when the link is refused at booking time', async () => {
    const a = api({ redeem: vi.fn(() => Promise.reject(new GiftLinkError())) });
    setup(a);
    await fillAddress();
    await screen.findByText('Serviceable');
    await userEvent.selectOptions(screen.getByLabelText('Room 1'), 'r1');
    await userEvent.selectOptions(screen.getByLabelText('Room 2'), 'r2');

    await userEvent.click(screen.getByRole('button', { name: 'Book my gift' }));

    await waitFor(() => expect(screen.getByRole('heading', { name: 'This gift link cannot be used' })).toBeInTheDocument());
  });

  it('formats service dates without a time-zone shift', () => {
    expect(formatServiceDate('2027-04-03')).toBe('Sat, Apr 3, 2027');
  });
});
