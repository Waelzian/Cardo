import { zh } from "./zh";
import { en } from "./en";

export type Lang = "zh" | "en";
export type MessageKey = keyof typeof zh;

export const messages: Record<Lang, Record<MessageKey, string>> = { zh, en };
