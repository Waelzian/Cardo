import http from "k6/http";
import { check } from "k6";

// api_key 回归：demo 路由 /demo-api/* + consumer group 白名单 + limit-count。
export const options = {
  scenarios: {
    api_key: {
      executor: "constant-arrival-rate",
      rate: 2000,
      timeUnit: "1s",
      duration: "60s",
      preAllocatedVUs: 100,
      maxVUs: 300,
    },
  },
  thresholds: {
    http_req_failed: ["rate<0.01"],
    http_req_duration: ["p(95)<30"],
    checks: ["rate>0.99"],
  },
};

const key = __ENV.CARDO_API_KEY;
const base = __ENV.APISIX_BASE || "http://127.0.0.1:9080";

export default function () {
  const response = http.get(`${base}/demo-api/ping`, {
    headers: { "X-Demo": "on", apikey: key },
  });
  check(response, { "status 200": (r) => r.status === 200 });
}
