import { render, screen } from '@testing-library/react';
import userEvent from '@testing-library/user-event';
import { describe, expect, it, vi } from 'vitest';
import { PartToggle } from './PartToggle';

describe('PartToggle', () => {
  it('lists interior only, exterior only and both, with the current choice checked', () => {
    render(<PartToggle value="both" onChange={() => undefined} />);

    expect(screen.getByRole('group', { name: 'What should we decorate?' })).toBeInTheDocument();
    expect(screen.getByRole('radio', { name: 'Interior and exterior' })).toBeChecked();
    expect(screen.getByRole('radio', { name: 'Interior only' })).not.toBeChecked();
    expect(screen.getByRole('radio', { name: 'Exterior only' })).not.toBeChecked();
  });

  it('reports the chosen part', async () => {
    const onChange = vi.fn();
    render(<PartToggle value="both" onChange={onChange} />);

    await userEvent.click(screen.getByRole('radio', { name: 'Exterior only' }));

    expect(onChange).toHaveBeenCalledWith('ext');
  });

  it('has nothing checked and flags invalid when no part is chosen', () => {
    render(<PartToggle value="" onChange={() => undefined} invalid describedBy="why" />);

    screen.getAllByRole('radio').forEach((r) => expect(r).not.toBeChecked());
    expect(screen.getByRole('group', { name: 'What should we decorate?' })).toHaveAttribute('aria-invalid', 'true');
    expect(screen.getByRole('group')).toHaveAttribute('aria-describedby', 'why');
  });
});
