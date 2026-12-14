// XH02: signed-in users read their feed (following + explore), open comments, poll the unread counter.
// Run:  k6 run perf/feed.js   (env TOURV_DEMO_PASSWORD = Seed:Demo:Password, demo data from `seed-demo`)
import http from 'k6/http';
import { check, sleep } from 'k6';
import { BASE, login, markdownSummary, stages, summaryTrendStats, thresholdsFor } from './common.js';

const NAMES = ['feed-following', 'feed-explore', 'comments', 'unread-count'];

export const options = { stages, thresholds: thresholdsFor(NAMES), summaryTrendStats, setupTimeout: '180s' };

export function setup() {
  const password = __ENV.TOURV_DEMO_PASSWORD;
  if (!password) throw new Error('Set TOURV_DEMO_PASSWORD (the Seed:Demo:Password user-secret)');
  const tokens = [];
  const users = Number(__ENV.USERS || 100);
  for (let i = 1; i <= users; i++) tokens.push(login(`demo${String(i).padStart(3, '0')}@demo.tourv.local`, password));
  return { tokens };
}

export default function (data) {
  const auth = { Authorization: `Bearer ${data.tokens[(__VU - 1) % data.tokens.length]}` };

  const feed = http.get(`${BASE}/api/v1/feed?limit=20`, { headers: auth, tags: { name: 'feed-following' } });
  check(feed, { 'feed 200': (r) => r.status === 200 });
  const items = feed.status === 200 ? feed.json('items') : [];
  if (items && items.length > 0) {
    const post = items[Math.floor(Math.random() * items.length)].post;
    const comments = http.get(`${BASE}/api/v1/posts/${post.id}/comments?limit=20`, { headers: auth, tags: { name: 'comments' } });
    check(comments, { 'comments 200': (r) => r.status === 200 });
  }
  sleep(1);

  const explore = http.get(`${BASE}/api/v1/feed?mode=explore&limit=20`, { headers: auth, tags: { name: 'feed-explore' } });
  check(explore, { 'explore 200': (r) => r.status === 200 });
  const unread = http.get(`${BASE}/api/v1/notifications/unread-count`, { headers: auth, tags: { name: 'unread-count' } });
  check(unread, { 'unread 200': (r) => r.status === 200 });
  sleep(1);
}

export function handleSummary(data) {
  const md = markdownSummary(data, 'Bảng tin (XH02), người dùng đã đăng nhập', NAMES);
  return { stdout: md, [__ENV.SUMMARY || 'perf/results/feed.md']: md };
}
