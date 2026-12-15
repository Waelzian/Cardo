import http from "k6/http";
import { check } from "k6";

const base = __ENV.BASE_URL || "http://127.0.0.1:9088";
const path = __ENV.ROUTE_PATH || "/shared/ping";
const rate = Number(__ENV.RATE || "5000");

export const options = {
  scenarios: {
    public: {
      executor: "constant-arrival-rate",
      rate,
      timeUnit: "1s",
      duration: __ENV.DURATION || "60s",
      preAllocatedVUs: Number(__ENV.PRE_VUS || "200"),
      maxVUs: Number(__ENV.MAX_VUS || "800"),
    },
  },
  thresholds: {
    http_req_failed: ["rate<0.001"],
    http_req_duration: ["p(95)<20"],
  },
};

export default function () {
  const response = http.get(`${base}${path}`, { tags: { segment: "public" } });
  check(response, {
    "status is 200": (result) => result.status === 200,
    "no server error": (result) => result.status < 500,
  });
}
