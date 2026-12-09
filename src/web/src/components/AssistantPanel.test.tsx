import { render, screen, waitFor, within } from '@testing-library/react';
import userEvent from '@testing-library/user-event';
import { MemoryRouter } from 'react-router-dom';
import { describe, expect, it, vi } from 'vitest';
import { AssistantPanel, type AssistantReplyData, type AssistantSuggestionData } from './AssistantPanel';
import { UnauthorizedError } from '../pages/Profile';

const suggestion: AssistantSuggestionData = {
  packageId: 'p1', packageName: 'Fall Cozy Home', collection: 'Fall', scope: 'BOTH', tier: 'SIGNATURE', rooms: 3, addOns: [],
  price: { amount: 990, minor: 99000, currency: 'USD' },
  includes: ['Interior: 3 rooms included (Living room); items: 2 x Wreath', 'Exterior: base areas (Porch)'],
};

const reply = (over: Partial<AssistantReplyData> = {}): AssistantReplyData => ({
  text: 'I suggest Fall Cozy Home.', suggestion, cartChanged: false, lineId: null, checkoutPath: null, ...over,
});

function setup(send: (t: string) => Promise<AssistantReplyData>, onSignedOut?: () => void) {
  render(
    <MemoryRouter>
      <AssistantPanel greeting="Hi! Tell me your home, season and budget." send={send} onSignedOut={onSignedOut} />
    </MemoryRouter>,
  );
}

describe('AssistantPanel', () => {
  it('starts with the greeting, a message box and the hand-off link', () => {
    setup(vi.fn());

    expect(screen.getByRole('log')).toHaveTextContent('Hi! Tell me your home, season and budget.');
    expect(screen.getByLabelText('Your message')).toBeInTheDocument();
    expect(screen.getByRole('link', { name: 'Talk to a person instead' })).toHaveAttribute('href', '/handoff');
    expect(screen.getByRole('button', { name: 'Send' })).toBeDisabled();
  });

  it('AC-080: shows the answer with the suggested package, its contents and the engine price', async () => {
    const send = vi.fn(() => Promise.resolve(reply()));
    setup(send);

    await userEvent.type(screen.getByLabelText('Your message'), 'Fall, 3 bedrooms, front porch, around $1,000.');
    await userEvent.click(screen.getByRole('button', { name: 'Send' }));

    expect(send).toHaveBeenCalledWith('Fall, 3 bedrooms, front porch, around $1,000.');
    const card = await screen.findByRole('region', { name: 'Suggested package' });
    expect(card).toHaveTextContent('Fall Cozy Home: interior + exterior, Signature');
    expect(card).toHaveTextContent('$990.00');
    expect(card).toHaveTextContent('with 3 rooms');
    expect(card).toHaveTextContent('Interior: 3 rooms included');
    expect(screen.getByLabelText('Your message')).toHaveValue('');
    expect(screen.queryByRole('link', { name: 'View your cart' })).not.toBeInTheDocument();
  });

  it('AC-081: Add to cart sends an explicit instruction, and only then the cart links appear', async () => {
    const send = vi
      .fn<(t: string) => Promise<AssistantReplyData>>()
      .mockResolvedValueOnce(reply())
      .mockResolvedValueOnce(reply({ text: 'It is in your cart.', suggestion: null, cartChanged: true, lineId: 'l1', checkoutPath: '/checkout' }));
    setup(send);
    await userEvent.type(screen.getByLabelText('Your message'), 'Fall please');
    await userEvent.click(screen.getByRole('button', { name: 'Send' }));
    const card = await screen.findByRole('region', { name: 'Suggested package' });
    expect(send).toHaveBeenCalledTimes(1);

    await userEvent.click(within(card).getByRole('button', { name: 'Add to cart' }));

    expect(send).toHaveBeenLastCalledWith('Add it to my cart');
    expect(await screen.findByRole('link', { name: 'View your cart' })).toHaveAttribute('href', '/cart');
    expect(screen.getByRole('link', { name: 'Go to checkout' })).toHaveAttribute('href', '/checkout');
    expect(screen.getByRole('log')).toHaveTextContent('It is in your cart.');
  });

  it('AC-081: change buttons send edit instructions for the latest suggestion only', async () => {
    const send = vi
      .fn<(t: string) => Promise<AssistantReplyData>>()
      .mockResolvedValueOnce(reply())
      .mockResolvedValueOnce(reply({ text: 'Updated.', suggestion: { ...suggestion, tier: 'PREMIUM', price: { amount: 1290, minor: 129000, currency: 'USD' } } }));
    setup(send);
    await userEvent.type(screen.getByLabelText('Your message'), 'Fall please');
    await userEvent.click(screen.getByRole('button', { name: 'Send' }));
    await userEvent.click(await screen.findByRole('button', { name: 'Change to Premium' }));

    expect(send).toHaveBeenLastCalledWith('Make it Premium');
    await waitFor(() => expect(screen.getAllByRole('region', { name: 'Suggested package' })).toHaveLength(2));
    expect(screen.getAllByRole('button', { name: 'Add to cart' })).toHaveLength(1);
    expect(screen.getAllByRole('region', { name: 'Suggested package' })[1]).toHaveTextContent('$1,290.00');
  });

  it('shows a busy status while waiting and blocks a second send', async () => {
    let finish: (r: AssistantReplyData) => void = () => {};
    const send = vi.fn(() => new Promise<AssistantReplyData>((resolve) => { finish = resolve; }));
    setup(send);

    await userEvent.type(screen.getByLabelText('Your message'), 'Hello');
    await userEvent.click(screen.getByRole('button', { name: 'Send' }));

    expect(screen.getByRole('status')).toHaveTextContent('The assistant is typing...');
    expect(screen.getByRole('button', { name: 'Send' })).toBeDisabled();
    finish(reply({ suggestion: null }));
    await waitFor(() => expect(screen.queryByRole('status')).not.toBeInTheDocument());
  });

  it('shows the error state with a staff contact when the assistant fails, and keeps the conversation', async () => {
    setup(vi.fn(() => Promise.reject(new Error('boom'))));

    await userEvent.type(screen.getByLabelText('Your message'), 'Hello');
    await userEvent.click(screen.getByRole('button', { name: 'Send' }));

    const alert = await screen.findByRole('alert');
    expect(alert).toHaveTextContent('The assistant is unavailable right now.');
    expect(within(alert).getByRole('link', { name: 'Contact staff' })).toHaveAttribute('href', '/handoff');
    expect(screen.getByRole('log')).toHaveTextContent('Hello');
  });

  it('tells the page when the customer is signed out', async () => {
    const onSignedOut = vi.fn();
    setup(vi.fn(() => Promise.reject(new UnauthorizedError())), onSignedOut);

    await userEvent.type(screen.getByLabelText('Your message'), 'Hello');
    await userEvent.click(screen.getByRole('button', { name: 'Send' }));

    await waitFor(() => expect(onSignedOut).toHaveBeenCalled());
  });
});
