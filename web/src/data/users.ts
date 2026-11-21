export type UserStatus = "active" | "pending" | "disabled";

export type UserRecord = {
  id: string;
  accession: string;
  name: string;
  email: string;
  status: UserStatus;
  roles: string[];
  groups: string[];
  mfa: "totp" | "passkey" | null;
  lastSeen: string | null;
};

export type UserReference = {
  key: "sessions" | "clients" | "assignments" | "groups";
  count: number;
  tone: "strong" | "medium" | "dim";
};

export const users: UserRecord[] = [
  {
    id: "018f8d5e-4c6a-7c3a-9d0e-2b7a5f1c8e01",
    accession: "U-0184",
    name: "Alice Chen",
    email: "alice@example.test",
    status: "active",
    roles: ["platform-admin"],
    groups: ["Platform Ops"],
    mfa: "totp",
    lastSeen: "11-21 14:32",
  },
  {
    id: "018f8d5e-4c6a-7c3a-9d0e-2b7a5f1c8e02",
    accession: "U-0183",
    name: "Miguel Santos",
    email: "miguel@example.test",
    status: "active",
    roles: ["developer"],
    groups: ["Application"],
    mfa: "passkey",
    lastSeen: "11-21 13:58",
  },
  {
    id: "018f8d5e-4c6a-7c3a-9d0e-2b7a5f1c8e03",
    accession: "U-0182",
    name: "Priya Raman",
    email: "priya@example.test",
    status: "active",
    roles: ["platform-viewer"],
    groups: ["Security"],
    mfa: "totp",
    lastSeen: "11-21 12:04",
  },
  {
    id: "018f8d5e-4c6a-7c3a-9d0e-2b7a5f1c8e04",
    accession: "U-0181",
    name: "Tomás Rivera",
    email: "tomas@example.test",
    status: "pending",
    roles: [],
    groups: ["Contractors"],
    mfa: null,
    lastSeen: null,
  },
  {
    id: "018f8d5e-4c6a-7c3a-9d0e-2b7a5f1c8e05",
    accession: "U-0180",
    name: "Hana Sato",
    email: "hana@example.test",
    status: "active",
    roles: ["developer"],
    groups: ["Application"],
    mfa: "totp",
    lastSeen: "11-20 19:41",
  },
  {
    id: "018f8d5e-4c6a-7c3a-9d0e-2b7a5f1c8e06",
    accession: "U-0179",
    name: "Omar Haddad",
    email: "omar@example.test",
    status: "disabled",
    roles: ["platform-viewer"],
    groups: ["Platform Ops"],
    mfa: null,
    lastSeen: "10-28 09:12",
  },
  {
    id: "018f8d5e-4c6a-7c3a-9d0e-2b7a5f1c8e07",
    accession: "U-0178",
    name: "Elena Petrova",
    email: "elena@example.test",
    status: "active",
    roles: ["developer"],
    groups: ["Data Platform"],
    mfa: "passkey",
    lastSeen: "11-21 11:26",
  },
  {
    id: "018f8d5e-4c6a-7c3a-9d0e-2b7a5f1c8e08",
    accession: "U-0177",
    name: "Jonas Weber",
    email: "jonas@example.test",
    status: "active",
    roles: [],
    groups: ["Application"],
    mfa: "totp",
    lastSeen: "11-19 16:03",
  },
  {
    id: "018f8d5e-4c6a-7c3a-9d0e-2b7a5f1c8e09",
    accession: "U-0176",
    name: "Mei Lin",
    email: "mei@example.test",
    status: "active",
    roles: ["platform-admin"],
    groups: ["Platform Ops"],
    mfa: "totp",
    lastSeen: "11-21 14:18",
  },
  {
    id: "018f8d5e-4c6a-7c3a-9d0e-2b7a5f1c8e10",
    accession: "U-0175",
    name: "Rafael Costa",
    email: "rafael@example.test",
    status: "pending",
    roles: [],
    groups: ["Contractors"],
    mfa: null,
    lastSeen: null,
  },
  {
    id: "018f8d5e-4c6a-7c3a-9d0e-2b7a5f1c8e11",
    accession: "U-0174",
    name: "Aiko Tanaka",
    email: "aiko@example.test",
    status: "active",
    roles: ["developer"],
    groups: ["Data Platform"],
    mfa: "passkey",
    lastSeen: "11-20 10:07",
  },
  {
    id: "018f8d5e-4c6a-7c3a-9d0e-2b7a5f1c8e12",
    accession: "U-0173",
    name: "Samir Khan",
    email: "samir@example.test",
    status: "active",
    roles: [],
    groups: ["Support"],
    mfa: "totp",
    lastSeen: "11-18 15:52",
  },
];

export const aliceReferences: UserReference[] = [
  { key: "sessions", count: 2, tone: "strong" },
  { key: "clients", count: 4, tone: "medium" },
  { key: "assignments", count: 1, tone: "dim" },
  { key: "groups", count: 2, tone: "medium" },
];
