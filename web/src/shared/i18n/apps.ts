import { catalogZh } from "./apps/catalog.zh";
import { quickZh } from "./apps/quick.zh";
import { blueprintZh } from "./apps/blueprint.zh";
import { wizardZh } from "./apps/wizard.zh";
import { deploymentsZh } from "./apps/deployments.zh";
import { operationsZh } from "./apps/operations.zh";
import { catalogEn } from "./apps/catalog.en";
import { quickEn } from "./apps/quick.en";
import { blueprintEn } from "./apps/blueprint.en";
import { wizardEn } from "./apps/wizard.en";
import { deploymentsEn } from "./apps/deployments.en";
import { operationsEn } from "./apps/operations.en";

export const appsZh = {
  ...catalogZh,
  ...quickZh,
  ...blueprintZh,
  ...wizardZh,
  ...deploymentsZh,
  ...operationsZh,
} as const;

export const appsEn = {
  ...catalogEn,
  ...quickEn,
  ...blueprintEn,
  ...wizardEn,
  ...deploymentsEn,
  ...operationsEn,
};
