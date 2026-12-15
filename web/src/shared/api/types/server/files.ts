export interface ServerFileEntry {
  name: string;
  path: string;
  isDirectory: boolean;
  size: number;
  modifiedAt: string | null;
  mode: string;
}

export interface ServerFileList {
  serverId: string;
  path: string;
  entries: ServerFileEntry[];
  truncated: boolean;
}

export interface ServerFileOpResult {
  success: boolean;
  path: string;
  error: string | null;
}

export interface ServerFileTransfer {
  id: string;
  serverId: string;
  direction: string;
  path: string;
  sizeBytes: number;
  sha256: string | null;
  status: string;
  startedAt: string;
  completedAt: string | null;
  error: string | null;
}

export interface ServerFileContent {
  path: string;
  content: string | null;
  sha256: string | null;
  size: number;
  truncated: boolean;
  readOnly: boolean;
  encoding: string;
  hasBom: boolean;
  crlf: boolean;
}

export interface SaveServerFileResponse {
  sha256: string;
  size: number;
}
