import type { MessageKey } from "@/shared/i18n/messages";
import { splitCommandLine } from "@/shared/lib/commandLine";

export type PortRow = { id: string; containerPort: string; hostPort: string; protocol: "tcp" | "udp" };
export type EnvRow = { id: string; name: string; value: string };
export type VolumeRow = { id: string; containerPath: string; readOnly: boolean };

export type RuntimeKind = "container" | "process";
export type PlatformKind = "linux" | "windows";

export type ProcessInput = {
  artifactUrl: string;
  sha256: string;
  command: string;
  args: string;
  workingDir: string;
  platform: PlatformKind;
};

export type QuickManifestInput = {
  name: string;
  slug: string;
  version: string;
  description: string;
  runtime: RuntimeKind;
  image: string;
  process: ProcessInput;
  ports: PortRow[];
  envs: EnvRow[];
  volumes: VolumeRow[];
};

export type QuickManifestResult =
  | { ok: true; manifest: string }
  | { ok: false; error: MessageKey };

let sequence = 0;
export const rowId = () => `row-${++sequence}`;

export function slugify(value: string): string {
  const slug = value
    .toLowerCase()
    .normalize("NFKD")
    .replace(/[^a-z0-9]+/g, "-")
    .replace(/^-+|-+$/g, "");
  return slug.length >= 2 ? slug.slice(0, 81) : "";
}

function port(value: string): number | null {
  const parsed = Number(value);
  return Number.isInteger(parsed) && parsed >= 1 && parsed <= 65535 ? parsed : null;
}

function buildPorts(rows: PortRow[]): QuickManifestResult | Array<{ name: string; containerPort: number; protocol: string; defaultHostPort?: number }> {
  const payload: Array<{ name: string; containerPort: number; protocol: string; defaultHostPort?: number }> = [];
  const seen = new Set<string>();

  for (const row of rows) {
    if (!row.containerPort.trim() && !row.hostPort.trim()) {
      continue;
    }

    const containerPort = port(row.containerPort);
    const hostPort = row.hostPort.trim() ? port(row.hostPort) : null;
    if (containerPort === null || (row.hostPort.trim() && hostPort === null)) {
      return { ok: false, error: "apps.quick.invalidPort" };
    }

    const key = `${row.protocol}/${containerPort}`;
    if (seen.has(key)) {
      return { ok: false, error: "apps.quick.duplicatePort" };
    }
    seen.add(key);

    payload.push({
      name: `${row.protocol}-${containerPort}`,
      containerPort,
      protocol: row.protocol,
      ...(hostPort === null ? {} : { defaultHostPort: hostPort }),
    });
  }

  return payload;
}

function buildEnv(rows: EnvRow[]): QuickManifestResult | Array<{ name: string; value: string }> {
  const payload: Array<{ name: string; value: string }> = [];
  for (const row of rows) {
    if (!row.name.trim() && !row.value.trim()) {
      continue;
    }
    if (!row.name.trim() || !row.value.trim()) {
      return { ok: false, error: "apps.quick.invalidEnv" };
    }
    payload.push({ name: row.name.trim(), value: row.value });
  }
  return payload;
}

function buildVolumes(rows: VolumeRow[]): QuickManifestResult | Array<{ name: string; containerPath: string; readOnly: boolean }> {
  const payload: Array<{ name: string; containerPath: string; readOnly: boolean }> = [];
  let index = 0;
  for (const row of rows) {
    if (!row.containerPath.trim()) {
      continue;
    }
    if (!row.containerPath.startsWith("/")) {
      return { ok: false, error: "apps.quick.invalidVolume" };
    }
    index += 1;
    payload.push({
      name: index === 1 ? "data" : `data-${index}`,
      containerPath: row.containerPath.trim(),
      readOnly: row.readOnly,
    });
  }
  return payload;
}

function isResult(value: unknown): value is QuickManifestResult {
  return typeof value === "object" && value !== null && "ok" in value;
}

function componentName(slug: string): string {
  return slug.slice(0, 63).replace(/-+$/, "") || "app";
}

/**
 * 严格按 `cardo.dev/v1` 生成 manifest。后端拒绝未声明字段，
 * 因此这里只输出已定义的结构，空的可选字段直接省略。
 */
export function buildQuickManifest(input: QuickManifestInput): QuickManifestResult {
  const { name, slug, version, description, runtime, image, process, ports, envs, volumes } = input;

  if (!name.trim()) {
    return { ok: false, error: "apps.quick.needName" };
  }

  if (!/^[a-z0-9][a-z0-9-]{1,80}$/.test(slug)) {
    return { ok: false, error: "apps.quick.needSlug" };
  }

  if (!/^\d+\.\d+\.\d+([-+][0-9A-Za-z.-]+)?$/.test(version.trim())) {
    return { ok: false, error: "apps.quick.needVersion" };
  }

  const portPayload = buildPorts(ports);
  if (isResult(portPayload)) {
    return portPayload;
  }

  const envPayload = buildEnv(envs);
  if (isResult(envPayload)) {
    return envPayload;
  }

  const metadata = {
    slug,
    name: name.trim(),
    version: version.trim(),
    ...(description.trim() ? { description: description.trim() } : {}),
  };

  if (runtime === "process") {
    const artifactUrl = process.artifactUrl.trim();
    const sha256 = process.sha256.trim().toLowerCase();
    const command = process.command.trim();
    const workingDir = process.workingDir.trim();

    if (artifactUrl) {
      const validUrl = artifactUrl.startsWith("/")
        || artifactUrl.startsWith("https://")
        || artifactUrl.startsWith("http://");
      if (!validUrl) {
        return { ok: false, error: "apps.quick.invalidArtifact" };
      }
      if (!/^[a-f0-9]{64}$/.test(sha256)) {
        return { ok: false, error: "apps.quick.needSha" };
      }
    } else if (!command) {
      return { ok: false, error: "apps.quick.needCommand" };
    }

    if (workingDir.replace(/\\/g, "/").split("/").includes("..")) {
      return { ok: false, error: "apps.quick.invalidWorkdir" };
    }

    const args = splitCommandLine(process.args);

    return {
      ok: true,
      manifest: JSON.stringify({
        apiVersion: "cardo.dev/v1",
        kind: "Application",
        metadata,
        spec: {
          runtime: "process",
          processes: [{
            name: componentName(slug),
            ...(artifactUrl ? { artifactUrl, sha256 } : {}),
            ...(command ? { command } : {}),
            ...(args.length > 0 ? { args } : {}),
            ...(workingDir ? { workingDir } : {}),
            ports: portPayload,
            env: envPayload,
          }],
          constraints: { os: process.platform, arch: ["amd64", "arm64"] },
        },
      }, null, 2),
    };
  }

  if (!image.trim()) {
    return { ok: false, error: "apps.quick.needImage" };
  }

  const volumePayload = buildVolumes(volumes);
  if (isResult(volumePayload)) {
    return volumePayload;
  }

  return {
    ok: true,
    manifest: JSON.stringify({
      apiVersion: "cardo.dev/v1",
      kind: "Application",
      metadata,
      spec: {
        containers: [{
          name: componentName(slug),
          image: image.trim(),
          ports: portPayload,
          env: envPayload,
          volumes: volumePayload,
        }],
      },
    }, null, 2),
  };
}
