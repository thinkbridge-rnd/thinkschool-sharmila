import http from 'k6/http';
import { check } from 'k6';

// 100 users send 1000 requests in total for the same page of the quote list.
export const options = { vus: 100, iterations: 1000 };

// Another address: k6 run -e BASE_URL=http://localhost:5080 load-test.js
const baseUrl = __ENV.BASE_URL || 'http://localhost:5000';

export default function () {
  const res = http.get(`${baseUrl}/api/quotes?page=1&size=10`);
  check(res, { 'status is 200': (r) => r.status === 200 });
}
