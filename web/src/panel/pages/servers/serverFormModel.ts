import type { Server, ServerStatus } from "@/shared/api/types";
import { RECOMMENDED_APPROVALS } from "./serverFormat";

export type ServerFormState = {
  name: string;
  hostname: string;
  address: string;
  privateIp: string;
  tunnelIp: string;
  publicIp: string;
  tags: string;
  readOnly: boolean;
  maintenanceMode: boolean;
  filesEnabled: boolean;
  terminalEnabled: boolean;
  approvals: string[];
  status: ServerStatus;
};

export function initialServerFormState(server: Server | null): ServerFormState {
  return {
    name: server?.name ?? "",
    hostname: server?.hostname ?? "",
    address: server?.displayAddress ?? "",
    privateIp: server?.privateIp ?? "",
    tunnelIp: server?.tunnelIp ?? "",
    publicIp: server?.publicIp ?? "",
    tags: server?.tags.join(", ") ?? "",
    readOnly: server?.readOnly ?? true,
    maintenanceMode: server?.maintenanceMode ?? false,
    filesEnabled: server?.filesEnabled ?? false,
    terminalEnabled: server?.terminalEnabled ?? false,
    approvals: server?.approvalActions ?? [...RECOMMENDED_APPROVALS],
    status: server?.status ?? "active",
  };
}
