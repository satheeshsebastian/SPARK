// Minimal ambient typing so tests can read source files without depending on @types/node.
declare module 'node:fs' {
  export function readFileSync(path: URL, encoding: 'utf8'): string;
}
