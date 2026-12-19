// Injetado pelo Vite no build (ver vite.config.ts).
declare const __APP_VERSION__: string;

export const APP_VERSION: string = __APP_VERSION__;

// Compara versões AAAA.MM.DD-n. Devolve >0 se a é mais nova que b, <0 se for mais antiga, 0 se forem iguais.
export function compareVersions(a: string, b: string): number {
  const parse = (v: string) => {
    const [date, build = '0'] = v.split('-');
    return [...date.split('.').map(Number), Number(build)];
  };
  const pa = parse(a);
  const pb = parse(b);
  for (let i = 0; i < Math.max(pa.length, pb.length); i++) {
    const diff = (pa[i] ?? 0) - (pb[i] ?? 0);
    if (diff !== 0) return diff;
  }
  return 0;
}
