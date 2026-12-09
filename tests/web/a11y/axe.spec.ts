import { createElement } from 'react';
import { render } from '@testing-library/react';
import { MemoryRouter } from 'react-router-dom';
import { axe } from 'vitest-axe';
import * as matchers from 'vitest-axe/matchers';
import { describe, expect, it } from 'vitest';
import { DesignSystem } from '../../../src/web/src/pages/DesignSystem';
import { Errors } from '../../../src/web/src/pages/Errors';
import { Field } from '../../../src/web/src/components/Field';
import { SiteHeader } from '../../../src/web/src/components/SiteHeader';

expect.extend(matchers);

// jsdom cannot compute colour contrast; contrast is asserted from the tokens in DesignSystem.test.tsx.
const opts = { rules: { 'color-contrast': { enabled: false }, region: { enabled: false } } };
const wrap = (el: ReturnType<typeof createElement>) =>
  createElement(MemoryRouter, null, createElement('main', null, el));

async function violations(el: ReturnType<typeof createElement>) {
  const { container } = render(wrap(el));
  return (await axe(container, opts)).violations;
}

describe('axe accessibility (AC-098..AC-101)', () => {
  it('Design system default state has no violations', async () => {
    expect(await violations(createElement(DesignSystem))).toEqual([]);
  });
  it('Design system states has no violations', async () => {
    expect(await violations(createElement(DesignSystem, { state: 'states' }))).toEqual([]);
  });
  it.each(['notfound', 'forbidden', 'servererror', 'offline'] as const)('Errors %s has no violations', async (kind) => {
    expect(await violations(createElement(Errors, { kind }))).toEqual([]);
  });
  it('SiteHeader has no violations', async () => {
    const { container } = render(createElement(MemoryRouter, null, createElement(SiteHeader, { cartCount: 2, onSeasonChange: () => {} })));
    expect((await axe(container, opts)).violations).toEqual([]);
  });
  it('Field with error has no violations', async () => {
    expect(await violations(createElement(Field, { id: 'x', label: 'X', hint: 'h', error: 'bad' }))).toEqual([]);
  });
});
