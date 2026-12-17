// Runtime security verification. Reads the test signing secret from JWT_TEST_SECRET only;
// never prints secrets or tokens. No database writes are performed.
import { createHmac } from 'node:crypto';
import { readFileSync } from 'node:fs';
import http from 'node:http';

const cfg = JSON.parse(readFileSync(new URL('../Backend/appsettings.json', import.meta.url), 'utf8'));
const secret = process.env.JWT_TEST_SECRET;
if (!secret || secret.length < 32) { console.error('JWT_TEST_SECRET must be set (>=32 chars)'); process.exit(2); }

const b64 = (v) => Buffer.from(typeof v === 'string' ? v : JSON.stringify(v)).toString('base64')
  .replace(/=/g, '').replace(/\+/g, '-').replace(/\//g, '_');
const now = Math.floor(Date.now() / 1000);
const h = b64({ alg: 'HS256', typ: 'JWT' });
const p = b64({ nameid: '2', email: 'verify@example.invalid', unique_name: 'Verify User', role: 'Admin',
  IsActive: 'True', iss: cfg.JwtSettings.Issuer, aud: cfg.JwtSettings.Audience, nbf: now - 10, exp: now + 3600 });
const token = `${h}.${p}.${createHmac('sha256', secret).update(`${h}.${p}`).digest('base64')
  .replace(/=/g, '').replace(/\+/g, '-').replace(/\//g, '_')}`;

function call(method, path, { auth = false, body = null } = {}) {
  return new Promise((resolve) => {
    const headers = { Accept: 'application/json' };
    if (auth) headers.Authorization = `Bearer ${token}`;
    if (body) headers['Content-Type'] = 'application/json';
    const req = http.request({ host: '127.0.0.1', port: 5015, path, method, headers }, (res) => {
      let text = '';
      res.on('data', (c) => { text += c; });
      res.on('end', () => resolve({ status: res.statusCode, body: text }));
    });
    req.on('error', () => resolve({ status: 0, body: '' }));
    if (body) req.write(JSON.stringify(body));
    req.end();
  });
}

const results = [];
const check = (name, ok) => { results.push(ok); console.log(`${ok ? 'PASS' : 'FAIL'}  ${name}`); };

const userList = await call('GET', '/api/user', { auth: true });
check('GET /api/user returns 200', userList.status === 200);
check('user list contains no passwordHash field', !userList.body.toLowerCase().includes('passwordhash'));
check('user list contains no stored hash pattern', !userList.body.includes('$pbkdf2-sha256$'));

const userDetail = await call('GET', '/api/user/2', { auth: true });
check('GET /api/user/2 contains no passwordHash field', !userDetail.body.toLowerCase().includes('passwordhash'));

const me = await call('GET', '/api/auth/me', { auth: true });
check('GET /api/auth/me contains no passwordHash field', !me.body.toLowerCase().includes('passwordhash'));

const invalidLogin = { email: 'no-such-user@example.invalid', password: 'not-a-real-password' };
const loginStatuses = [];
for (let i = 0; i < 6; i++) loginStatuses.push((await call('POST', '/api/auth/login', { body: invalidLogin })).status);
console.log(`login statuses: ${JSON.stringify(loginStatuses)}`);
check('authentication endpoint returns 429 after limit', loginStatuses.includes(429));

const unrelated = await call('GET', '/api/vehicle', { auth: true });
check('normal authenticated API is not rate limited', unrelated.status === 200);

console.log(`Security verification: ${results.filter(Boolean).length}/${results.length} checks passed`);
process.exit(results.every(Boolean) ? 0 : 1);
