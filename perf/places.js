// DD01-DD03, PR, TI: guests explore places (search, nearby, map viewport, detail, reviews, prices, ideal time).
// Run:  k6 run perf/places.js
import http from 'k6/http';
import { check, sleep } from 'k6';
import { BASE, markdownSummary, stages, summaryTrendStats, thresholdsFor } from './common.js';

const NAMES = ['search', 'nearby', 'map', 'detail', 'reviews', 'prices', 'ideal-time'];
const WORDS = ['ca phe', 'cho', 'bao tang', 'pho', 'nha tho', 'cong vien', 'banh mi', 'chua'];

export const options = { stages, thresholds: thresholdsFor(NAMES), summaryTrendStats };

export function setup() {
  // Places of TP.HCM ranked by rating: the ones people open most (they have prices and check-ins).
  const r = http.get(`${BASE}/api/v1/places?provinceId=79&sort=rating&size=50&page=1`);
  if (r.status !== 200) throw new Error(`setup: ${r.status} ${r.body}`);
  return { ids: r.json('items').map((p) => p.id) };
}

function pick(list) {
  return list[Math.floor(Math.random() * list.length)];
}

export default function (data) {
  const ok = (name) => ({ [`${name} 200`]: (r) => r.status === 200 });
  check(http.get(`${BASE}/api/v1/places?q=${encodeURIComponent(pick(WORDS))}&provinceId=79&page=1&size=20`, { tags: { name: 'search' } }), ok('search'));
  const lat = 10.74 + Math.random() * 0.08;
  const lng = 106.64 + Math.random() * 0.1;
  check(http.get(`${BASE}/api/v1/places?lat=${lat}&lng=${lng}&radiusKm=3&sort=distance&size=20`, { tags: { name: 'nearby' } }), ok('nearby'));
  check(http.get(`${BASE}/api/v1/places/map?minLat=${lat - 0.03}&minLng=${lng - 0.03}&maxLat=${lat + 0.03}&maxLng=${lng + 0.03}&limit=500`,
    { tags: { name: 'map' } }), ok('map'));
  sleep(1);

  const id = pick(data.ids);
  check(http.get(`${BASE}/api/v1/places/${id}`, { tags: { name: 'detail' } }), ok('detail'));
  check(http.get(`${BASE}/api/v1/places/${id}/reviews?limit=10`, { tags: { name: 'reviews' } }), ok('reviews'));
  check(http.get(`${BASE}/api/v1/places/${id}/prices`, { tags: { name: 'prices' } }), ok('prices'));
  check(http.get(`${BASE}/api/v1/places/${id}/ideal-time`, { tags: { name: 'ideal-time' } }), ok('ideal-time'));
  sleep(1);
}

export function handleSummary(data) {
  const md = markdownSummary(data, 'Khám phá địa điểm (DD01–DD03, PR, TI), khách chưa đăng nhập', NAMES);
  return { stdout: md, [__ENV.SUMMARY || 'perf/results/places.md']: md };
}
