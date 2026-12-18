import type { GatewayRoute } from "@/shared/api/types";

export interface SimulatedRouteMatch {
  route: GatewayRoute;
  matchedHost: string;
  matchedPath: string;
  exactPath: boolean;
  pathScore: number;
}

export interface RouteSimulationResult {
  matched: SimulatedRouteMatch | null;
  shadowed: SimulatedRouteMatch[];
  checkedCount: number;
}

export function simulateRouteMatch(
  routes: GatewayRoute[],
  input: { method: string; host: string; path: string },
): RouteSimulationResult {
  const method = input.method.trim().toUpperCase() || "GET";
  const host = normalizeHost(input.host);
  const path = normalizePath(input.path);
  const httpRoutes = routes.filter((route) => route.enabled && route.kind !== "stream");
  const candidates: SimulatedRouteMatch[] = [];

  for (const route of httpRoutes) {
    if (route.methods.length > 0 && !route.methods.some((m) => m.toUpperCase() === method)) {
      continue;
    }

    const matchedHost = matchHostList(route.hosts, host);
    if (matchedHost === null) {
      continue;
    }

    const pathMatch = matchPathList(route.paths, path);
    if (!pathMatch) {
      continue;
    }

    candidates.push({
      route,
      matchedHost,
      matchedPath: pathMatch.value,
      exactPath: pathMatch.exact,
      pathScore: pathMatch.score,
    });
  }

  candidates.sort((a, b) => {
    if (b.route.priority !== a.route.priority) return b.route.priority - a.route.priority;
    if (a.exactPath !== b.exactPath) return a.exactPath ? -1 : 1;
    if (b.pathScore !== a.pathScore) return b.pathScore - a.pathScore;
    return a.route.name.localeCompare(b.route.name);
  });

  return {
    matched: candidates[0] ?? null,
    shadowed: candidates.slice(1),
    checkedCount: httpRoutes.length,
  };
}

function normalizeHost(raw: string): string {
  const trimmed = raw.trim().toLowerCase();
  const idx = trimmed.indexOf(":");
  return idx >= 0 ? trimmed.slice(0, idx) : trimmed;
}

function normalizePath(raw: string): string {
  const trimmed = raw.trim();
  if (!trimmed) return "/";
  return trimmed.startsWith("/") ? trimmed : `/${trimmed}`;
}

function matchHostList(patterns: string[], host: string): string | null {
  if (patterns.length === 0) return "*";
  if (!host) return null;
  for (const pattern of patterns) {
    const p = pattern.trim().toLowerCase();
    if (!p || p === "*") return p || "*";
    if (p.startsWith("*.")) {
      const suffix = p.slice(1);
      if (host.endsWith(suffix) && host.length > suffix.length) return p;
    } else if (p === host) {
      return p;
    }
  }
  return null;
}

function matchPathList(
  paths: GatewayRoute["paths"],
  requestPath: string,
): { value: string; exact: boolean; score: number } | null {
  if (paths.length === 0) {
    return { value: "/*", exact: false, score: 0 };
  }

  let best: { value: string; exact: boolean; score: number } | null = null;
  for (const entry of paths) {
    const val = entry.value.trim() || "/";
    const isPrefix = entry.type === "prefix" || val.endsWith("*");
    const base = val.endsWith("*") ? val.slice(0, -1) : val;
    const hit = isPrefix
      ? requestPath.startsWith(base || "/")
      : requestPath === val;
    if (!hit) continue;

    const candidate = { value: val, exact: !isPrefix, score: base.length };
    if (!best || (candidate.exact && !best.exact) || (candidate.exact === best.exact && candidate.score > best.score)) {
      best = candidate;
    }
  }
  return best;
}
