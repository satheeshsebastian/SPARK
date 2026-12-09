import { readFileSync } from 'node:fs';
import { render, screen } from '@testing-library/react';
import { describe, expect, it } from 'vitest';
import { DesignSystem } from './DesignSystem';

const read = (p: string) => readFileSync(new URL(p, import.meta.url), 'utf8');
const tokens = read('../styles/tokens.css');
const appCss = read('../styles/app.css');
const seasonsCss = read('../styles/seasons.css');

function lum(hex: string) {
  const c = [1, 3, 5].map((i) => parseInt(hex.slice(i, i + 2), 16) / 255).map((v) => (v <= 0.03928 ? v / 12.92 : ((v + 0.055) / 1.055) ** 2.4));
  return 0.2126 * c[0] + 0.7152 * c[1] + 0.0722 * c[2];
}
function contrast(a: string, b: string) {
  const [x, y] = [lum(a), lum(b)].sort((p, q) => q - p);
  return (x + 0.05) / (y + 0.05);
}
function season(name: string) {
  const block = tokens.match(new RegExp(`body\\[data-theme="${name}"\\]\\s*\\{([^}]*)\\}`))![1];
  const get = (v: string) => block.match(new RegExp(`--${v}:\\s*(#[0-9a-fA-F]{6})`))![1];
  return { accent: get('accent'), strong: get('accent-strong'), soft: get('accent-soft') };
}
const rootVar = (v: string) => tokens.match(new RegExp(`--${v}:\\s*(#[0-9a-fA-F]{6})`))![1];

describe('DesignSystem (SCR-062)', () => {
  it('default: shows swatches for all four seasons and the heading', () => {
    render(<DesignSystem />);
    expect(screen.getByRole('heading', { level: 1, name: 'SPARK design system' })).toBeInTheDocument();
    for (const n of ['Fall', 'Spring', 'Christmas', 'Summer']) expect(screen.getByText(n, { selector: 'strong' })).toBeInTheDocument();
  });

  it('states: loading, empty, error, success and disabled examples', () => {
    render(<DesignSystem state="states" />);
    expect(screen.getByRole('heading', { name: 'Standard states' })).toBeInTheDocument();
    expect(screen.getAllByRole('status').length).toBeGreaterThanOrEqual(2);
    expect(screen.getByRole('alert')).toHaveTextContent('Something went wrong.');
    expect(screen.getByRole('button', { name: 'Pay now' })).toBeDisabled();
  });

  it('informative images have alt text and decorative ones are hidden (AC-100)', () => {
    const { container, rerender } = render(<DesignSystem />);
    const imgs = screen.getAllByRole('img');
    expect(imgs).toHaveLength(4);
    imgs.forEach((i) => expect(i.getAttribute('aria-label')!.length).toBeGreaterThan(5));
    rerender(<DesignSystem state="states" />);
    const deco = container.querySelector('svg.art')!;
    expect(deco).toHaveAttribute('aria-hidden', 'true');
    expect(screen.queryAllByRole('img')).toHaveLength(0);
  });

  it('form samples have labels and an announced error (AC-099)', () => {
    render(<DesignSystem />);
    expect(screen.getByLabelText('Text field')).toBeInTheDocument();
    expect(screen.getByLabelText('Field with error')).toHaveAttribute('aria-invalid', 'true');
  });

  it.each(['fall', 'spring', 'christmas', 'summer'])('%s accent keeps >= 4.5:1 contrast (AC-101)', (name) => {
    const s = season(name);
    const onAccent = rootVar('color-on-accent');
    const ink = rootVar('color-ink');
    expect(contrast(onAccent, s.accent)).toBeGreaterThanOrEqual(4.5);
    expect(contrast(onAccent, s.strong)).toBeGreaterThanOrEqual(4.5);
    expect(contrast(ink, s.soft)).toBeGreaterThanOrEqual(4.5);
    expect(contrast(s.strong, rootVar('color-bg'))).toBeGreaterThanOrEqual(4.5);
  });

  it('seasonal accents come from shared tokens consumed via var(--accent) (AC-101)', () => {
    expect(seasonsCss).toContain('var(--accent)');
    expect(appCss).toContain("@import './seasons.css'");
    expect(seasonsCss).not.toMatch(/#[0-9a-f]{6}/i);
  });

  it('is mobile-first: base rules, then min-width media queries only (AC-098)', () => {
    expect(appCss).toMatch(/@media \(min-width: 768px\)/);
    expect(appCss).toMatch(/@media \(min-width: 1100px\)/);
    expect(appCss).not.toMatch(/max-width:\s*\d+px\)/);
    expect(appCss).toMatch(/\.skip-link/);
    expect(appCss).toMatch(/img, svg \{ max-width: 100%/);
  });
});
