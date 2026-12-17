// Computes median-of-trials comparison from benchmark-*.json files. No dependencies.
import { readFileSync, writeFileSync } from 'node:fs';

const read = (name) => JSON.parse(readFileSync(new URL(`./benchmark-${name}.json`, import.meta.url), 'utf8'));
const median = (values) => {
  const s = [...values].sort((a, b) => a - b);
  const mid = Math.floor(s.length / 2);
  return s.length % 2 ? s[mid] : (s[mid - 1] + s[mid]) / 2;
};
const round = (n) => Number(n.toFixed(2));

const trials = [1, 2, 3];
const base = trials.map((t) => read(`baseline-t${t}`));
const after = trials.map((t) => read(`after-t${t}`));
const names = base[0].results.map((r) => r.endpoint);

const rows = names.map((name) => {
  const pick = (runs, field) => runs.map((r) => r.results.find((x) => x.endpoint === name)[field]);
  const bAvg = median(pick(base, 'avgMs'));
  const aAvg = median(pick(after, 'avgMs'));
  const bP95 = median(pick(base, 'p95Ms'));
  const aP95 = median(pick(after, 'p95Ms'));
  const bRps = median(pick(base, 'rps'));
  const aRps = median(pick(after, 'rps'));
  const pct = (b, a) => round(((b - a) / b) * 100);
  return {
    endpoint: name,
    baselineAvgMs: round(bAvg), optimizedAvgMs: round(aAvg), avgImprovementPct: pct(bAvg, aAvg),
    baselineP95Ms: round(bP95), optimizedP95Ms: round(aP95), p95ImprovementPct: pct(bP95, aP95),
    baselineRps: round(bRps), optimizedRps: round(aRps), rpsImprovementPct: pct(aRps, bRps)
  };
});

console.log('endpoint            baseAvg  optAvg  avgΔ%   baseP95  optP95  p95Δ%   baseRPS  optRPS  rpsΔ%');
for (const r of rows) {
  console.log(
    `${r.endpoint.padEnd(18)} ${String(r.baselineAvgMs).padStart(7)} ${String(r.optimizedAvgMs).padStart(7)} ${String(r.avgImprovementPct).padStart(6)} ` +
    `${String(r.baselineP95Ms).padStart(8)} ${String(r.optimizedP95Ms).padStart(7)} ${String(r.p95ImprovementPct).padStart(6)} ` +
    `${String(r.baselineRps).padStart(8)} ${String(r.optimizedRps).padStart(7)} ${String(r.rpsImprovementPct).padStart(6)}`
  );
}
writeFileSync(new URL('./benchmark-comparison.json', import.meta.url), `${JSON.stringify({ trials, rows }, null, 2)}\n`);
