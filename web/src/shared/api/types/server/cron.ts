export interface ServerCronEntry {
  id: string;
  name: string;
  schedule: string;
  command: string;
  user: string;
  enabled: boolean;
  file: string;
}

export interface ServerCronList {
  items: ServerCronEntry[];
}

export interface SaveServerCronPayload {
  id: string | null;
  name: string;
  schedule: string;
  command: string;
  enabled: boolean;
}

export interface ServerCommandTemplate {
  id: string;
  name: string;
  category: string;
  action: string;
  defaultTarget: string | null;
  description: string | null;
  createdByUserId: string | null;
  createdByName: string | null;
  createdAt: string;
  updatedAt: string;
}

export interface SaveServerCommandTemplatePayload {
  name: string;
  category: string;
  action: string;
  defaultTarget: string | null;
  description: string | null;
}
