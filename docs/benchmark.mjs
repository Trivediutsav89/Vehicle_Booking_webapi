// Local, dependency-free benchmark harness for the Vehicle Booking API.
// Reads JWT settings locally, signs a short-lived test token internally, and never prints secrets or tokens.
// Usage: node docs/benchmark.mjs <label> <requestsPerEndpoint> <concurrency>
// Example: node docs/benchmark.mjs baseline 200 10

import { createHmac } from 'node:crypto';
import { readFileSync, writeFileSync } from 'node:fs';
import http from 'node:http';

const [label = 'run', countArg = '200', concArg = '10'] = process.argv.slice(2);
const REQUESTS = Number(countArg);
const CONCURRENCY = Number(concArg);

const configPath = new URL('../Backend/appsettings.json', import.meta.url);
const cfg = JSON.parse(readFileSync(configPath, 'utf8'));
const jwt = cfg.JwtSettings;

const b64url = (value) => Buffer.from(typeof value === 'string' ? value : JSON.stringify(value))
  .toString('base64').replace(/=/g, '').replace(/\+/g, '-').replace(/\//g, '_');

function makeToken() {
  const header = b64url({ alg: 'HS256', typ: 'JWT' });
  const now = Math.floor(Date.now() / 1000);
  const payload = b64url({
    nameid: '2',
    email: 'local-benchmark@example.invalid',
    unique_name: 'Local Benchmark',
    role: 'Admin',
    IsActive: 'True',
    iss: jwt.Issuer,
    aud: jwt.Audience,
    nbf: now - 10,
    exp: now + 3600
  });
  const signingInput = `${header}.${payload}`;
  const signature = createHmac('sha256', jwt.SecretKey).update(signingInput).digest('base64')
    .replace(/=/g, '').replace(/\+/g, '-').replace(/\//g, '_');
  return `${signingInput}.${signature}`;
}

const token = makeToken();

const ENDPOINTS = [
  { name: 'auth/me', path: '/api/auth/me' },
  { name: 'vehicle/list', path: '/api/vehicle' },
  { name: 'vehicle/detail', path: '/api/vehicle/1' },
  { name: 'vehicle/filter', path: '/api/vehicle/filter?type=SUV&isAvailable=true&minCapacity=5' },
  { name: 'driver/list', path: '/api/driver' },
  { name: 'booking/list', path: '/api/booking' },
  { name: 'payment/list', path: '/api/payment' },
  { name: 'user/list', path: '/api/user' }
];

function request(path) {
  return new Promise((resolve) => {
    const started = performance.now();
    const req = http.request({
      host: '127.0.0.1', port: Number(process.env.BENCH_PORT || 5015), path, method: 'GET',
      headers: { Authorization: `Bearer ${token}`, Accept: 'application/json' }
    }, (res) => {
      let bytes = 0;
      res.on('data', (chunk) => { bytes += chunk.length; });
      res.on('end', () => resolve({ status: res.statusCode, ms: performance.now() - started, bytes }));
    });
    req.on('error', (err) => resolve({ status: 0, ms: performance.now() - started, error: err.message }));
    req.end();
  });
}

const quantile = (sorted, q) => {
  if (!sorted.length) return null;
  const pos = (sorted.length - 1) * q;
  const lo = Math.floor(pos), hi = Math.ceil(pos);
  return sorted[lo] + (sorted[hi] - sorted[lo]) * (pos - lo);
};

async function measureEndpoint(endpoint) {
  for (let i = 0; i < 5; i++) await request(endpoint.path); // warm-up, excluded

  const samples = [];
  let next = 0;
  const wallStart = performance.now();
  await Promise.all(Array.from({ length: Math.min(CONCURRENCY, REQUESTS) }, async () => {
    while (true) {
      const index = next++;
      if (index >= REQUESTS) return;
      samples.push(await request(endpoint.path));
    }
  }));
  const wallSeconds = (performance.now() - wallStart) / 1000;
  const times = samples.map((s) => s.ms).sort((a, b) => a - b);
  const status = {};
  for (const s of samples) status[s.status] = (status[s.status] || 0) + 1;

  return {
    endpoint: endpoint.name,
    requests: samples.length,
    concurrency: CONCURRENCY,
    wallSeconds: Number(wallSeconds.toFixed(3)),
    rps: Number((samples.length / wallSeconds).toFixed(1)),
    minMs: Number((times[0] ?? 0).toFixed(2)),
    medianMs: Number(quantile(times, 0.5).toFixed(2)),
    avgMs: Number((times.reduce((a, b) => a + b, 0) / times.length).toFixed(2)),
    p90Ms: Number(quantile(times, 0.9).toFixed(2)),
    p95Ms: Number(quantile(times, 0.95).toFixed(2)),
    p99Ms: Number(quantile(times, 0.99).toFixed(2)),
    maxMs: Number((times[times.length - 1] ?? 0).toFixed(2)),
    statusDistribution: status,
    avgBytes: Math.round(samples.reduce((a, s) => a + (s.bytes || 0), 0) / samples.length)
  };
}

const results = [];
for (const endpoint of ENDPOINTS) {
  const result = await measureEndpoint(endpoint);
  results.push(result);
  console.log(`${endpoint.name.padEnd(16)} avg=${result.avgMs}ms p95=${result.p95Ms}ms rps=${result.rps} status=${JSON.stringify(result.statusDistribution)}`);
}

const outPath = new URL(`./benchmark-${label}.json`, import.meta.url);
writeFileSync(outPath, `${JSON.stringify({ label, requests: REQUESTS, concurrency: CONCURRENCY, results }, null, 2)}\n`);
console.log(`Raw results: ${outPath.pathname}`);
