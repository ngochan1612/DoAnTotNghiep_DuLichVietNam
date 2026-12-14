// Shared settings of the TourV load tests.
import http from 'k6/http';

export const BASE = __ENV.BASE_URL || 'http://localhost:5000';

/** 100 virtual users: ramp up 20 s, hold 60 s, ramp down 10 s. */
export const stages = [
  { duration: '20s', target: Number(__ENV.VUS || 100) },
  { duration: __ENV.HOLD || '60s', target: Number(__ENV.VUS || 100) },
  { duration: '10s', target: 0 },
];

/** Global target plus one sub-metric per endpoint (k6 only reports sub-metrics that have a threshold). */
export function thresholdsFor(names) {
  const t = { http_req_duration: ['p(95)<1000'], http_req_failed: ['rate<0.01'] };
  for (const n of names) {
    t[`http_req_duration{name:${n}}`] = ['p(95)<1000'];
    t[`http_reqs{name:${n}}`] = ['count>=0']; // only to get the count per endpoint
  }
  return t;
}

export const summaryTrendStats = ['avg', 'med', 'p(90)', 'p(95)', 'p(99)', 'max'];

export function login(email, password) {
  const r = http.post(`${BASE}/api/v1/auth/login`, JSON.stringify({ email, password }), {
    headers: { 'Content-Type': 'application/json' },
    tags: { name: 'login' },
  });
  if (r.status !== 200) throw new Error(`login ${email}: ${r.status} ${r.body}`);
  return r.json('accessToken');
}

function ms(v) {
  return v === undefined ? '-' : `${Math.round(v)}`;
}

/** Markdown table for docs/metrics.md: one row per endpoint, then the totals. */
export function markdownSummary(data, title, names) {
  const m = data.metrics;
  const total = m.http_reqs.values.count;
  const seconds = data.state.testRunDurationMs / 1000;
  const lines = [
    `### ${title}`,
    '',
    `${m.vus_max.values.max} người dùng ảo đồng thời, ${Math.round(seconds)} giây, ${total} request ` +
      `(${m.http_reqs.values.rate.toFixed(1)} request/giây), lỗi ${(m.http_req_failed.values.rate * 100).toFixed(2)} %.`,
    '',
    '| Endpoint | Số request | TB (ms) | Trung vị | P90 | P95 | P99 | Max | P95 < 1 s |',
    '|---|---:|---:|---:|---:|---:|---:|---:|:---:|',
  ];
  const row = (label, v, count) =>
    `| ${label} | ${count} | ${ms(v.avg)} | ${ms(v.med)} | ${ms(v['p(90)'])} | ${ms(v['p(95)'])} | ${ms(v['p(99)'])} | ${ms(v.max)} | ${v['p(95)'] < 1000 ? 'Đạt' : 'Không đạt'} |`;
  for (const n of names) {
    const metric = m[`http_req_duration{name:${n}}`];
    const reqs = m[`http_reqs{name:${n}}`];
    if (metric) lines.push(row(n, metric.values, reqs ? reqs.values.count : '—'));
  }
  lines.push(row('**Tất cả**', m.http_req_duration.values, total));
  return lines.join('\n') + '\n';
}
