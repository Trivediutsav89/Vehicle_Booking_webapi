// Read-only local verification of authentication, roles and ownership. No data writes.
import { createHmac } from 'node:crypto';
import { readFileSync } from 'node:fs';
import http from 'node:http';

const cfg = JSON.parse(readFileSync(new URL('../Backend/appsettings.json', import.meta.url), 'utf8'));
const jwt = cfg.JwtSettings;
const b64url = (v) => Buffer.from(typeof v === 'string' ? v : JSON.stringify(v)).toString('base64')
  .replace(/=/g, '').replace(/\+/g, '-').replace(/\//g, '_');
const tokenFor = (role, id) => {
  const h = b64url({ alg: 'HS256', typ: 'JWT' });
  const now = Math.floor(Date.now() / 1000);
  const p = b64url({ nameid: String(id), email: 'verify@example.invalid', unique_name: 'Verify User',
    role, IsActive: 'True', iss: jwt.Issuer, aud: jwt.Audience, nbf: now - 10, exp: now + 3600 });
  const s = createHmac('sha256', process.env.JWT_TEST_SECRET || jwt.SecretKey).update(`${h}.${p}`).digest('base64')
    .replace(/=/g, '').replace(/\+/g, '-').replace(/\//g, '_');
  return `${h}.${p}.${s}`;
};
const admin = tokenFor('Admin', 2);
const user = tokenFor('User', 2);

function get(path, token) {
  return new Promise((resolve) => {
    const headers = token ? { Authorization: `Bearer ${token}` } : {};
    const req = http.request({ host: '127.0.0.1', port: Number(process.env.BENCH_PORT || 5015), path, method: 'GET', headers },
      (res) => { res.resume(); res.on('end', () => resolve(res.statusCode)); });
    req.on('error', () => resolve(0));
    req.end();
  });
}

const checks = [
  ['public endpoint without token', '/api/test/public', null, 200],
  ['protected endpoint without token', '/api/test/protected', null, 401],
  ['protected endpoint with User token', '/api/test/protected', user, 200],
  ['admin endpoint with Admin token', '/api/test/admin', admin, 200],
  ['admin endpoint with User token', '/api/test/admin', user, 403],
  ['user endpoint with User token', '/api/test/user', user, 200],
  ['user list with Admin token', '/api/user', admin, 200],
  ['user list with User token', '/api/user', user, 403],
  ['own booking with User token', '/api/booking/1', user, 200],
  ["other user's booking with User token", '/api/booking/2', user, 403],
  ['own payment with User token', '/api/payment/1', user, 200],
  ["other user's profile with User token", '/api/user/3', user, 403],
  ['vehicle list with User token', '/api/vehicle', user, 200]
];

let failed = 0;
for (const [name, path, token, expected] of checks) {
  const actual = await get(path, token);
  const ok = actual === expected;
  if (!ok) failed++;
  console.log(`${ok ? 'PASS' : 'FAIL'}  ${name}: expected ${expected}, got ${actual}`);
}
console.log(`Verification: ${checks.length - failed}/${checks.length} checks passed`);
process.exit(failed ? 1 : 0);
