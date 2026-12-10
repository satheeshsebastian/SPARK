import { render, screen } from '@testing-library/react';
import userEvent from '@testing-library/user-event';
import { MemoryRouter, Route, Routes } from 'react-router-dom';
import { afterEach, beforeEach, describe, expect, it, vi } from 'vitest';
import { Handoff, defaultHandoffApi, type HandoffApi, type HandoffData } from './Handoff';
import { UnauthorizedError } from './Profile';

const draft: HandoffData = {
  reference: '', reason: 'QUOTE', reasonLabel: 'Custom quote', locationName: 'Dallas-Fort Worth', email: 'jordan@example.com', sent: false,
  summary: 'Custom quote. Customer said: I need a custom 12-ft entry tree', message: 'Review the summary, then send it to our team.',
};
const sent: HandoffData = { ...draft, reference: 'HO-0112AB', sent: true, message: 'Sent. Reference HO-0112AB is in the Dallas-Fort Worth queue.' };

function api(over: Partial<HandoffApi> = {}): HandoffApi {
  return {
    preview: vi.fn(() => Promise.resolve(draft)),
    send: vi.fn(() => Promise.resolve({ status: 'ok' as const, handoff: sent })),
    ...over,
  };
}

function setup(a: HandoffApi, url = '/handoff?session=s1') {
  render(
    <MemoryRouter initialEntries={[url]}>
      <Routes>
        <Route path="/handoff" element={<Handoff api={a} />} />
        <Route path="/signin" element={<h1>Sign in page</h1>} />
        <Route path="/" element={<h1>Home</h1>} />
      </Routes>
    </MemoryRouter>,
  );
}

beforeEach(() => sessionStorage.setItem('spark.session', JSON.stringify({ accessToken: 'a', refreshToken: 'r-token' })));
afterEach(() => {
  sessionStorage.clear();
  vi.unstubAllGlobals();
});

describe('Handoff page (SCR-034)', () => {
  it('shows loading, then the location team and the summary for staff', async () => {
    setup(api());

    expect(screen.getByRole('region', { name: 'Assistant: hand-off to staff: loading state' })).toBeInTheDocument();
    expect(await screen.findByRole('heading', { name: 'Talk to our team' })).toBeInTheDocument();
    expect(screen.getByText('Dallas-Fort Worth')).toBeInTheDocument();
    expect(screen.getByText(/I need a custom 12-ft entry tree/)).toBeInTheDocument();
    expect(screen.getByText(/do not include card details/)).toBeInTheDocument();
    expect(screen.getByRole('region', { name: 'Assistant: hand-off to staff: default state' })).toBeInTheDocument();
  });

  it('AC-085: sends the hand-off with the note and shows the queued state with the reference', async () => {
    const a = api();
    setup(a);

    await userEvent.type(await screen.findByLabelText('Anything to add?'), 'Evenings are best');
    await userEvent.click(screen.getByRole('button', { name: 'Send to staff' }));

    expect(a.send).toHaveBeenCalledWith('s1', 'Evenings are best');
    expect(await screen.findByRole('heading', { name: 'We have your request' })).toBeInTheDocument();
    expect(screen.getByRole('status')).toHaveTextContent('Reference HO-0112AB is in the Dallas-Fort Worth queue. We will email jordan@example.com.');
    expect(screen.getByRole('region', { name: 'Assistant: hand-off to staff: queued state' })).toBeInTheDocument();
  });

  it('uses the latest conversation when no session is in the link, and says customer care without a location', async () => {
    const a = api({ preview: vi.fn(() => Promise.resolve({ ...draft, locationName: null })) });
    setup(a, '/handoff');

    expect(await screen.findByText('customer care')).toBeInTheDocument();
    expect(a.preview).toHaveBeenCalledWith(null);
    await userEvent.click(screen.getByRole('button', { name: 'Send to staff' }));
    expect(a.send).toHaveBeenCalledWith(null, '');
  });

  it('shows a field error from the server', async () => {
    setup(api({ send: vi.fn(() => Promise.resolve({ status: 'invalid' as const, fields: { note: 'Use at most 500 characters.' } })) }));

    await userEvent.click(await screen.findByRole('button', { name: 'Send to staff' }));

    expect(await screen.findByText('Use at most 500 characters.')).toBeInTheDocument();
    expect(screen.getByLabelText('Anything to add?')).toBeInvalid();
  });

  it('shows an alert when sending fails and lets the customer retry', async () => {
    const send = vi.fn<HandoffApi['send']>().mockRejectedValueOnce(new Error('down')).mockResolvedValueOnce({ status: 'ok', handoff: sent });
    setup(api({ send }));

    await userEvent.click(await screen.findByRole('button', { name: 'Send to staff' }));
    expect(await screen.findByRole('alert')).toHaveTextContent('Your request was not sent');
    await userEvent.click(screen.getByRole('button', { name: 'Send to staff' }));

    expect(await screen.findByRole('heading', { name: 'We have your request' })).toBeInTheDocument();
  });

  it('shows the load error and retries', async () => {
    const preview = vi.fn<HandoffApi['preview']>().mockRejectedValueOnce(new Error('x')).mockResolvedValueOnce(draft);
    setup(api({ preview }));

    expect(await screen.findByRole('alert')).toHaveTextContent('We could not prepare the hand-off');
    await userEvent.click(screen.getByRole('button', { name: 'Try again' }));

    expect(await screen.findByRole('heading', { name: 'Talk to our team' })).toBeInTheDocument();
  });

  it('sends a signed-out customer to sign in, on load and on send', async () => {
    setup(api({ preview: vi.fn(() => Promise.reject(new UnauthorizedError())) }));
    expect(await screen.findByRole('heading', { name: 'Sign in page' })).toBeInTheDocument();
  });

  it('sends a customer whose session lapsed while sending to sign in', async () => {
    setup(api({ send: vi.fn(() => Promise.reject(new UnauthorizedError())) }));

    await userEvent.click(await screen.findByRole('button', { name: 'Send to staff' }));

    expect(await screen.findByRole('heading', { name: 'Sign in page' })).toBeInTheDocument();
  });

  it('defaultHandoffApi uses the session route or the latest-session route and maps statuses', async () => {
    const fetchMock = vi.fn().mockResolvedValue({ status: 201, ok: true, json: async () => sent });
    vi.stubGlobal('fetch', fetchMock);

    await defaultHandoffApi.send('s 1', ' hi ');
    expect(fetchMock.mock.calls[0][0]).toBe('/api/v1/assistant/sessions/s%201/handoff');
    expect(JSON.parse((fetchMock.mock.calls[0][1] as RequestInit).body as string)).toEqual({ note: 'hi' });
    await defaultHandoffApi.send(null, '');
    expect(fetchMock.mock.calls[1][0]).toBe('/api/v1/assistant/handoff');
    expect(JSON.parse((fetchMock.mock.calls[1][1] as RequestInit).body as string)).toEqual({ note: null });

    vi.stubGlobal('fetch', vi.fn().mockResolvedValue({ status: 400, ok: false, json: async () => ({ errors: { note: 'Too long' } }) }));
    expect(await defaultHandoffApi.send('s1', 'x')).toEqual({ status: 'invalid', fields: { note: 'Too long' } });
    vi.stubGlobal('fetch', vi.fn().mockResolvedValue({ status: 401, ok: false }));
    await expect(defaultHandoffApi.send('s1', 'x')).rejects.toBeInstanceOf(UnauthorizedError);
    await expect(defaultHandoffApi.preview('s1')).rejects.toBeInstanceOf(UnauthorizedError);
    vi.stubGlobal('fetch', vi.fn().mockResolvedValue({ status: 500, ok: false }));
    await expect(defaultHandoffApi.send('s1', 'x')).rejects.toThrow('Could not send');
    await expect(defaultHandoffApi.preview(null)).rejects.toThrow('Could not prepare');

    const ok = vi.fn().mockResolvedValue({ status: 200, ok: true, json: async () => draft });
    vi.stubGlobal('fetch', ok);
    await defaultHandoffApi.preview('s 1');
    expect(ok.mock.calls[0][0]).toBe('/api/v1/assistant/handoff?sessionId=s%201');
    await defaultHandoffApi.preview(null);
    expect(ok.mock.calls[1][0]).toBe('/api/v1/assistant/handoff');
  });
});
