import { render, screen } from '@testing-library/react';
import userEvent from '@testing-library/user-event';
import { describe, expect, it } from 'vitest';
import { Field } from './Field';

describe('Field', () => {
  it('associates a visible label with the control (AC-099)', () => {
    render(<Field id="email" label="Email" type="email" />);
    expect(screen.getByLabelText('Email')).toHaveAttribute('type', 'email');
  });

  it('links hint and announces the error with aria-invalid and aria-describedby (AC-099)', () => {
    render(<Field id="pw" label="Password" hint="At least 12 characters" error="Too short" />);
    const input = screen.getByLabelText('Password');
    expect(input).toHaveAttribute('aria-invalid', 'true');
    expect(input.getAttribute('aria-describedby')).toBe('pw-h pw-e');
    expect(screen.getByRole('alert')).toHaveTextContent('Too short');
    expect(document.getElementById('pw-e')).toBe(screen.getByRole('alert'));
  });

  it('has no aria-invalid or description when there is no hint or error', () => {
    render(<Field id="n" label="Name" />);
    const input = screen.getByLabelText('Name');
    expect(input).not.toHaveAttribute('aria-invalid');
    expect(input).not.toHaveAttribute('aria-describedby');
    expect(screen.queryByRole('alert')).toBeNull();
  });

  it('is reachable by keyboard in order (AC-099)', async () => {
    render(<><Field id="a" label="A" /><Field id="b" label="B" /><button type="button">Go</button></>);
    const user = userEvent.setup();
    await user.tab();
    expect(screen.getByLabelText('A')).toHaveFocus();
    await user.tab();
    expect(screen.getByLabelText('B')).toHaveFocus();
    await user.tab();
    expect(screen.getByRole('button', { name: 'Go' })).toHaveFocus();
  });

  it('supports custom controls via render with the same ARIA wiring', () => {
    render(
      <Field id="s" label="Season" error="Pick one" render={(aria) => <select {...aria}><option>Fall</option></select>} />,
    );
    expect(screen.getByLabelText('Season')).toHaveAttribute('aria-invalid', 'true');
  });
});
