import type { savePackageZh } from "./savePackage.zh";

export const savePackageEn: Record<keyof typeof savePackageZh, string> = {
  "savePackage.action": "Save as package",
  "savePackage.title": "Save as store package",
  "savePackage.subtitle": "Register the current deployment config as a reusable store package.",
  "savePackage.name": "Package name",
  "savePackage.slug": "Slug",
  "savePackage.slugHint": "Lowercase letters, digits and dashes; generated when empty.",
  "savePackage.version": "Version",
  "savePackage.versionHint": "Bumps the minor version when empty.",
  "savePackage.submit": "Save package",
  "savePackage.done": "Registered as a store package.",
  "savePackage.created": "Package {{slug}} {{version}} created.",
  "savePackage.releaseNotes": "Generated from a deployment",
};
