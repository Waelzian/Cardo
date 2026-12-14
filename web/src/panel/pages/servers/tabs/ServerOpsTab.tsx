import type { Server } from "@/shared/api/types";
import { CommandPanel } from "../ops/CommandPanel";
import { CronPanel } from "../ops/CronPanel";
import { ReplayPanel } from "../ops/ReplayPanel";

export function ServerOpsTab({ server }: { server: Server }) {
  return (
    <>
      <CommandPanel server={server} />
      <CronPanel server={server} />
      <ReplayPanel server={server} />
    </>
  );
}
