import http from "k6/http";
import { check } from "k6";

const base = __ENV.BASE_URL || "http://127.0.0.1:9088";
const path = __ENV.ROUTE_PATH || "/shared/ping";
const rate = Number(__ENV.RATE || "2000");

// 故障切换：运行期间手动停止一套 APISIX，观察 HAProxy 在 10 秒内转移流量。
export const options = {
  scenarios: {
    failover: {
      executor: "constant-arrival-rate",
      rate,
      timeUnit: "1s",
      duration: __ENV.DURATION || "60s",
      preAllocatedVUs: Number(__ENV.PRE_VUS || "120"),
      maxVUs: Number(__ENV.MAX_VUS || "400"),
    },
  },
  thresholds: {
    http_req_duration: ["p(95)<50"],
  },
};

export default function () {
  const response = http.get(`${base}${path}`, { tags: { segment: "failover" } });
  check(response, {
    "status is 200": (result) => result.status === 200,
  });
}
