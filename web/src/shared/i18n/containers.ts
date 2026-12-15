import { workbenchZh } from "./containers/workbench.zh";
import { exposeZh } from "./containers/expose.zh";
import { freeformZh } from "./containers/freeform.zh";
import { savePackageZh } from "./containers/savePackage.zh";
import { workbenchEn } from "./containers/workbench.en";
import { exposeEn } from "./containers/expose.en";
import { freeformEn } from "./containers/freeform.en";
import { savePackageEn } from "./containers/savePackage.en";

export const containersZh = {
  ...workbenchZh,
  ...exposeZh,
  ...freeformZh,
  ...savePackageZh,
} as const;

export const containersEn: Record<keyof typeof containersZh, string> = {
  ...workbenchEn,
  ...exposeEn,
  ...freeformEn,
  ...savePackageEn,
};
