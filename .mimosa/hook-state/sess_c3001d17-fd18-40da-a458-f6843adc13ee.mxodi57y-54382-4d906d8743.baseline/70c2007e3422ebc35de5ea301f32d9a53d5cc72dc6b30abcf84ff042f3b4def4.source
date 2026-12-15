import http from "k6/http";
import { check } from "k6";

// 灰度回归：主集群 + traffic-split 规则；响应里的 instance 字段用于统计比例。
const base = __ENV.APISIX_BASE || "http://127.0.0.1:9080";

export const options = {
  scenarios: {
    gray: {
      executor: "constant-arrival-rate",
      rate: 500,
      timeUnit: "1s",
      duration: "60s",
      preAllocatedVUs: 50,
      maxVUs: 150,
    },
  },
  thresholds: {
    http_req_failed: ["rate<0.01"],
  },
};

export default function () {
  const response = http.get(`${base}/gray-demo/ping`, {
    headers: { "X-Gray": "on" },
  });

  check(response, {
    "status 200": (r) => r.status === 200,
    "instance is known": (r) =>
      ["upstream-a", "upstream-b"].includes(r.json("instance")),
  });
}
