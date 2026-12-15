import http from "k6/http";
import { check } from "k6";

const base = __ENV.BASE_URL || "http://127.0.0.1:9088";
const path = __ENV.ROUTE_PATH || "/secure/orders";
const token = __ENV.TOKEN;
const rate = Number(__ENV.RATE || "1500");
const extraHeaders = parseHeaders(__ENV.EXTRA_HEADERS);

if (!token) {
  throw new Error("TOKEN is required (provide an access token via the TOKEN environment variable)");
}

function parseHeaders(raw) {
  if (!raw) {
    return {};
  }

  try {
    const parsed = JSON.parse(raw);
    return parsed && typeof parsed === "object" && !Array.isArray(parsed) ? parsed : {};
  } catch {
    throw new Error("EXTRA_HEADERS must be a JSON object");
  }
}

export const options = {
  scenarios: {
    bearer: {
      executor: "constant-arrival-rate",
      rate,
      timeUnit: "1s",
      duration: __ENV.DURATION || "60s",
      preAllocatedVUs: Number(__ENV.PRE_VUS || "100"),
      maxVUs: Number(__ENV.MAX_VUS || "400"),
    },
  },
  thresholds: {
    http_req_failed: ["rate<0.001"],
    http_req_duration: ["p(95)<50"],
  },
};

export default function () {
  const response = http.get(`${base}${path}`, {
    headers: { Authorization: `Bearer ${token}`, ...extraHeaders },
    tags: { segment: "bearer" },
  });

  check(response, {
    "status is 200": (result) => result.status === 200,
    "no server error": (result) => result.status < 500,
  });
}
