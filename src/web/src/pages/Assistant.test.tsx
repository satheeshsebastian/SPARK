import { render, screen, waitFor } from '@testing-library/react';
import userEvent from '@testing-library/user-event';
import { MemoryRouter, Route, Routes } from 'react-router-dom';
import { afterEach, beforeEach, describe, expect, it, vi } from 'vitest';
import { Assistant, defaultAssistantApi, type AssistantApi } from './Assistant';
import { UnauthorizedError } from './Profile';

function api(over: Partial<AssistantApi> = {}): AssistantApi {
  return {
    start: vi.fn(() => Promise.resolve({ sessionId: 's1', greeting: 'Hi! Tell me your home, season and budget, and I will suggest a package.' })),
    send: vi.fn(() => Promise.resolve({ text: 'Fall Cozy Home is $990.', suggestion: null, cartChanged: false, lineId: null, checkoutPath: null })),
    ...over,
  };
}

function setup(a: AssistantApi) {
  render(
    <MemoryRouter initialEntries={['/assistant']}>
      <Routes>
        <Route path="/assistant" element={<Assistant api={a} />} />
        <Route path="/signin" element={<h1>Sign in page</h1>} />
        <Route path="/handoff" element={<h1>Hand-off page</h1>} />
      </Routes>
    </MemoryRouter>,
  );
}

beforeEach(() => sessionStorage.setItem('spark.session', JSON.stringify({ accessToken: 'a', refreshToken: 'r-token' })));
afterEach(() => {
  sessionStorage.clear();
  vi.unstubAllGlobals();
});

describe('Assistant page', () => {
  it('shows loading, then the default state with the greeting and the rules note', async () => {
    setup(api());

    expect(screen.getByRole('region', { name: 'Chat assistant: loading state' })).toHaveTextContent('Loading the assistant...');
    expect(await screen.findByRole('heading', { name: 'Chat assistant' })).toBeInTheDocument();
    expect(screen.getByText(/cannot take payments or refunds/)).toBeInTheDocument();
    expect(screen.getByRole('log')).toHaveTextContent('Hi! Tell me your home, season and budget');
    expect(screen.getByRole('region', { name: 'Chat assistant: default state' })).toBeInTheDocument();
  });

  it('AC-080: sends the message in the opened session and shows the answer', async () => {
    const a = api();
    setup(a);

    await userEvent.type(await screen.findByLabelText('Your message'), 'Fall, 3 bedrooms');
    await userEvent.click(screen.getByRole('button', { name: 'Send' }));

    expect(a.send).toHaveBeenCalledWith('s1', 'Fall, 3 bedrooms');
    expect(await screen.findByText('Fall Cozy Home is $990.')).toBeInTheDocument();
  });

  it('shows the error state with a staff link and retries', async () => {
    const start = vi
      .fn<AssistantApi['start']>()
      .mockRejectedValueOnce(new Error('down'))
      .mockResolvedValueOnce({ sessionId: 's2', greeting: 'Hello again.' });
    setup(api({ start }));

    const alert = await screen.findByRole('alert');
    expect(alert).toHaveTextContent('The assistant is unavailable right now.');
    expect(screen.getByRole('link', { name: 'Contact staff' })).toHaveAttribute('href', '/handoff');

    await userEvent.click(screen.getByRole('button', { name: 'Try again' }));

    expect(await screen.findByRole('log')).toHaveTextContent('Hello again.');
    expect(start).toHaveBeenCalledTimes(2);
  });

  it('sends a signed-out customer to sign in', async () => {
    setup(api({ start: vi.fn(() => Promise.reject(new UnauthorizedError())) }));

    expect(await screen.findByRole('heading', { name: 'Sign in page' })).toBeInTheDocument();
  });

  it('the default client posts to the assistant endpoints with the session credential', async () => {
    const fetchMock = vi.fn()
      .mockResolvedValueOnce(new Response(JSON.stringify({ sessionId: 's9', greeting: 'Hi' }), { status: 201 }))
      .mockResolvedValueOnce(new Response(JSON.stringify({ text: 'ok', suggestion: null, cartChanged: false, lineId: null, checkoutPath: null }), { status: 200 }))
      .mockResolvedValueOnce(new Response('{}', { status: 401 }));
    vi.stubGlobal('fetch', fetchMock);

    expect(await defaultAssistantApi.start()).toEqual({ sessionId: 's9', greeting: 'Hi' });
    expect((await defaultAssistantApi.send('s9', 'hello')).text).toBe('ok');
    await expect(defaultAssistantApi.send('s9', 'again')).rejects.toBeInstanceOf(UnauthorizedError);

    expect(fetchMock.mock.calls[0][0]).toBe('/api/v1/assistant/sessions');
    expect(fetchMock.mock.calls[1][0]).toBe('/api/v1/assistant/sessions/s9/messages');
    const init = fetchMock.mock.calls[1][1] as RequestInit;
    expect(init.method).toBe('POST');
    expect(init.body).toBe(JSON.stringify({ text: 'hello' }));
    expect((init.headers as Record<string, string>).Authorization).toBe('Bearer r-token');
    await waitFor(() => expect(fetchMock).toHaveBeenCalledTimes(3));
  });
});
