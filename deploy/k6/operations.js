import http from "k6/http";
import { Counter, Trend } from "k6/metrics";
import { sleep } from "k6";

const idp = __ENV.CARDO_IDP_URL || "http://cardo-host:5081";
const gateways = [
  {
    name: "jingmen",
    base: __ENV.CARDO_GATEWAY_JINGMEN_URL || "http://cardo-apisix:9080",
    apiKey: __ENV.CARDO_CODE_API_KEY_JINGMEN,
    basic: __ENV.GITEA_BASIC_AUTH_JINGMEN,
  },
  {
    name: "changsha",
    base: __ENV.CARDO_GATEWAY_CHANGSHA_URL || "http://cardo-apisix-b:9081",
    apiKey: __ENV.CARDO_CODE_API_KEY_CHANGSHA,
    basic: __ENV.GITEA_BASIC_AUTH_CHANGSHA,
  },
];
const clientId = __ENV.CARDO_OPERATIONS_CLIENT_ID;
const clientSecret = __ENV.CARDO_OPERATIONS_CLIENT_SECRET;
const resource = "urn:cardo:resource:operations";
const scope = "operations.read";
const requests = new Counter("cardo_operations_requests");
const failures = new Counter("cardo_operations_failures");
const latency = new Trend("cardo_operations_latency", true);
const clientAddresses = [
  "1.1.1.1", "8.8.8.8", "9.9.9.9", "114.114.114.114",
  "223.5.5.5", "119.29.29.29", "77.88.8.8", "208.67.222.222",
];

export const options = {
  scenarios: {
    operations: {
      executor: "constant-vus",
      vus: 4,
      duration: "365d",
      gracefulStop: "15s",
      exec: "runOperations",
    },
  },
};

let accessToken = "";
let tokenExpiresAt = 0;

function bearerToken() {
  if (accessToken && Date.now() < tokenExpiresAt) {
    return accessToken;
  }

  const response = http.post(idp + "/connect/token", {
    grant_type: "client_credentials",
    client_id: clientId,
    client_secret: clientSecret,
    resource,
    scope,
  }, { tags: { operation: "token" } });
  if (response.status !== 200 || !response.json("access_token")) {
    throw new Error(`identity token request failed with status ${response.status}`);
  }

  accessToken = response.json("access_token");
  const lifetime = Number(response.json("expires_in") || 3600);
  tokenExpiresAt = Date.now() + Math.max(300, lifetime - 300) * 1000;
  return accessToken;
}

function headers(extra) {
  return Object.assign({
    "User-Agent": "cardo-operations/1.0",
    "X-Forwarded-For": clientAddresses[Math.floor(Math.random() * clientAddresses.length)],
  }, extra || {});
}

function send(gateway, name, path, requestHeaders) {
  const response = http.get(gateway.base + path, {
    headers: headers(requestHeaders),
    tags: { operation: name, gateway: gateway.name },
  });
  requests.add(1);
  latency.add(response.timings.duration, { operation: name, gateway: gateway.name });
  if (response.status !== 200) {
    failures.add(1, { operation: name, gateway: gateway.name, status: String(response.status) });
  }
}

export function runOperations() {
  const gateway = gateways[Math.floor(Math.random() * gateways.length)];
  const choice = Math.random();
  if (choice < 0.30) {
    send(gateway, "code-version", "/code/api/v1/version");
  } else if (choice < 0.50) {
    send(gateway, "gateway-targets", "/metrics/api/v1/query?query=up");
  } else if (choice < 0.65) {
    send(gateway, "cardo-api-key", "/cardocode/api/v1/user", { apikey: gateway.apiKey });
  } else if (choice < 0.80) {
    send(gateway, "native-basic", "/native/code/api/v1/user", {
      Authorization: `Basic ${gateway.basic}`,
    });
  } else {
    send(gateway, "cardo-bearer", "/identity/metrics/api/v1/query?query=up", {
      Authorization: `Bearer ${bearerToken()}`,
    });
  }

  const phase = Math.floor(Date.now() / 60000) % 10;
  sleep(phase >= 7 && phase < 9 ? Math.random() * 0.25 + 0.1 : Math.random() * 1.4 + 0.5);
}
