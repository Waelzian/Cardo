import http from "k6/http";
import { check } from "k6";

// TLS/SNI 回归：证书由 ACME 或上传证书提供；hosts 把 SNI 域名解析到本机。
const target = __ENV.APISIX_IP || "127.0.0.1";

export const options = {
  insecureSkipTLSVerify: true,
  hosts: { "example.test": target },
  scenarios: {
    tls: {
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
  },
};

export default function () {
  const response = http.get("https://example.test:9443/shared/ping");
  check(response, { "status 200": (r) => r.status === 200 });
}
