import { flushSync } from "react-dom";
import { prefersReducedMotion } from "@/shared/hooks/useReducedMotion";

type ViewTransitionDocument = Document & {
  startViewTransition?: (callback: () => void) => {
    finished: Promise<void>;
  };
};

/**
 * 昼夜揭示：新主题从触发点像灯光一样铺开。
 * data-motion 只在过渡期间存在，对应的 ::view-transition 规则见 motion.css。
 * 页面路由与列表 / 详情切换不做过渡（0ms），内容自身的进场由骨架 → 内容的淡入承担。
 */
export function withThemeReveal(update: () => void, origin?: { x: number; y: number }) {
  const doc = document as ViewTransitionDocument;
  const root = document.documentElement;

  if (typeof doc.startViewTransition !== "function" || prefersReducedMotion()) {
    update();
    return;
  }

  if (origin) {
    root.style.setProperty("--m-reveal-x", `${origin.x}px`);
    root.style.setProperty("--m-reveal-y", `${origin.y}px`);
  }

  root.dataset.motion = "theme-reveal";

  try {
    const transition = doc.startViewTransition(() => {
      flushSync(update);
    });
    transition.finished.finally(() => {
      root.dataset.motion = "";
    });
  } catch {
    // 快照失败（例如文档不可见）时退回即时切换。
    root.dataset.motion = "";
    update();
  }
}
