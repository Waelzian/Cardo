import type { ServerListenPortInfo, ServerProcessInfo } from "@/shared/api/types";

export type ProcessSort = "cpu" | "memory";
export type ProcessView = "all" | "listening" | "zombie";

export interface ProcessGroup {
  key: string;
  name: string;
  count: number;
  cpuPercent: number;
  memoryBytes: number;
  state: string;
  user: string;
  users: string[];
  command: string;
  processes: ServerProcessInfo[];
  ports: ServerListenPortInfo[];
}

const STATE_RANK: Record<string, number> = { Z: 5, D: 4, R: 3, T: 2, S: 1, I: 0 };

export function stateCode(state: string): string {
  return state.trim().toUpperCase().slice(0, 1);
}

export function representativeState(states: string[]): string {
  return states.reduce((best, current) => {
    const rank = STATE_RANK[stateCode(current)] ?? -1;
    const bestRank = STATE_RANK[stateCode(best)] ?? -1;
    return rank > bestRank ? current : best;
  }, states[0] ?? "");
}

export function groupProcesses(
  processes: ServerProcessInfo[],
  ports: ServerListenPortInfo[],
  sort: ProcessSort,
): ProcessGroup[] {
  const byName = new Map<string, ServerProcessInfo[]>();
  for (const process of processes) {
    const name = process.name || "—";
    const list = byName.get(name);
    if (list) list.push(process);
    else byName.set(name, [process]);
  }

  const groups: ProcessGroup[] = [];
  for (const [name, members] of byName) {
    const pids = new Set(members.map((item) => item.pid));
    const memberPorts = ports.filter((port) => pids.has(port.pid)
      || (port.pid <= 0 && port.processName === name));
    const users = [...new Set(members.map((item) => item.user).filter(Boolean))];
    groups.push({
      key: name,
      name,
      count: members.length,
      cpuPercent: members.reduce((sum, item) => sum + (Number.isFinite(item.cpuPercent) ? Math.max(0, item.cpuPercent) : 0), 0),
      memoryBytes: members.reduce((sum, item) => sum + Math.max(0, item.memoryBytes), 0),
      state: representativeState(members.map((item) => item.state)),
      user: users.join(", "),
      users,
      command: members.find((item) => item.command)?.command ?? "",
      processes: [...members].sort((left, right) => sort === "memory"
        ? right.memoryBytes - left.memoryBytes
        : right.cpuPercent - left.cpuPercent),
      ports: memberPorts,
    });
  }

  return groups.sort((left, right) => sort === "memory"
    ? right.memoryBytes - left.memoryBytes || left.name.localeCompare(right.name)
    : right.cpuPercent - left.cpuPercent || left.name.localeCompare(right.name));
}

export function filterGroups(groups: ProcessGroup[], query: string, view: ProcessView): ProcessGroup[] {
  const keyword = query.trim().toLowerCase();
  return groups.filter((group) => {
    if (view === "listening" && group.ports.length === 0) return false;
    if (view === "zombie" && stateCode(group.state) !== "Z") return false;
    if (!keyword) return true;
    return group.name.toLowerCase().includes(keyword)
      || group.users.some((user) => user.toLowerCase().includes(keyword))
      || group.ports.some((port) => String(port.port).includes(keyword))
      || group.processes.some((item) => String(item.pid) === keyword || item.command.toLowerCase().includes(keyword));
  });
}
