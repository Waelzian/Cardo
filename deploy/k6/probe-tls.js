import http from "k6/http";
const target = __ENV.APISIX_IP || "127.0.0.1";
export const options = { insecureSkipTLSVerify: true, hosts: { "example.test": target }, vus: 1, iterations: 1 };
export default function () {
  const r = http.get("https://example.test:9443/shared/ping");
  console.log(`status=${r.status} error=${r.error} body=${String(r.body).slice(0,120)}`);
}
