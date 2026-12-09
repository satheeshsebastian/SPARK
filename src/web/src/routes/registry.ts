import type { ReactElement } from 'react';

/**
 * Route registry. Every file `src/routes/*.tsx` exports `routes: RouteDef[]`;
 * `import.meta.glob` collects them, so later stories only ADD a file and never edit shared files.
 */
export interface NavItem {
  section: string;
  label: string;
  order?: number;
}

export interface RouteDef {
  path: string;
  element: ReactElement;
  /** Shown in the staff side navigation when present. */
  nav?: NavItem;
}

export function collectRoutes(modules: Record<string, { routes?: RouteDef[] }>): RouteDef[] {
  return Object.keys(modules)
    .sort()
    .flatMap((k) => modules[k].routes ?? []);
}

const modules = import.meta.glob<{ routes?: RouteDef[] }>('./*.tsx', { eager: true });
// registry.ts is not a .tsx file, so it is never matched by the glob.
export const routes: RouteDef[] = collectRoutes(modules);
