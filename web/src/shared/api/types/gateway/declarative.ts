export type DeclarativeItemAction = "unchanged" | "adopt" | "conflict" | "invalid";

export interface DeclarativeItem {
  kind: string;
  id: string;
  action: DeclarativeItemAction;
  reason: string | null;
}

export interface DeclarativeImportResult {
  mode: "validate" | "adopt-native";
  dryRun: boolean;
  canApply: boolean;
  counts: {
    total: number;
    unchanged: number;
    adopt: number;
    conflict: number;
    invalid: number;
  };
  items: DeclarativeItem[];
  warnings: string[];
}

export interface DeclarativeSecretInput {
  kind: string;
  resourceId: string;
  fieldPath: string;
  value: string;
}
