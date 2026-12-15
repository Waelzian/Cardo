import { useLayoutEffect, useState, type CSSProperties, type RefObject } from "react";

type Placement = { x: number; y: number; width: number; height: number };

export type SlidingIndicator = {
  /** 铺满激活项的样式（扣除 inset）：用于轨道活动条、语言滑块。 */
  box: CSSProperties;
  /** 贴在激活项下缘的一条线的样式：用于页签下划线。 */
  underline: CSSProperties;
};

/**
 * 道岔：把指示器移到当前激活项上。
 * 首次定位不播动画；之后 deps 变化时只改 transform 与尺寸，位移交给 CSS 过渡。
 * deps 就是“激活项可能变了”的信号，需要原样响应。
 */
export function useSlidingIndicator(
  container: RefObject<HTMLElement | null>,
  selector: string,
  deps: readonly unknown[],
  { inset = 0 }: { inset?: number } = {},
): SlidingIndicator | null {
  const [placement, setPlacement] = useState<Placement | null>(null);

  useLayoutEffect(() => {
    const root = container.current;
    if (!root) {
      return;
    }

    const measure = () => {
      const target = root.querySelector<HTMLElement>(selector);
      setPlacement(target
        ? { x: target.offsetLeft, y: target.offsetTop, width: target.offsetWidth, height: target.offsetHeight }
        : null);
    };

    measure();

    const observer = new ResizeObserver(measure);
    observer.observe(root);
    // 首屏字体加载完会改变文字宽度，需要复测一次。
    document.fonts?.ready.then(measure).catch(() => undefined);

    return () => observer.disconnect();
  }, deps);

  if (!placement) {
    return null;
  }

  const left = placement.x + inset;
  const width = placement.width - inset * 2;

  return {
    box: {
      transform: `translate(${left}px, ${placement.y}px)`,
      width,
      height: placement.height,
    },
    underline: {
      // 落在激活项下缘，压住页签栏底部的那条分隔线。
      transform: `translate(${left}px, ${placement.y + placement.height - 1}px)`,
      width,
    },
  };
}
