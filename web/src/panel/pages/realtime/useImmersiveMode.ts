import { useCallback, useEffect, useState } from "react";

/**
 * 沉浸全屏：优先浏览器 Fullscreen API，失败时由 `.rtm-page--immersive`
 * 的固定视口层兜底，保证大屏常驻展示不被外围壳层打扰。
 */
export function useImmersiveMode() {
  const [immersive, setImmersive] = useState(false);

  const enter = useCallback(async () => {
    setImmersive(true);
    try {
      await document.documentElement.requestFullscreen?.();
    } catch {
      // 浏览器拒绝或环境不支持全屏时保留 CSS 全屏回退。
    }
  }, []);

  const exit = useCallback(async () => {
    setImmersive(false);
    if (!document.fullscreenElement) {
      return;
    }

    try {
      await document.exitFullscreen();
    } catch {
      // 退出失败时 CSS 已恢复，不影响页面使用。
    }
  }, []);

  const toggle = useCallback(() => {
    void (immersive ? exit() : enter());
  }, [immersive, enter, exit]);

  useEffect(() => {
    const onFullscreenChange = () => {
      if (!document.fullscreenElement) {
        setImmersive(false);
      }
    };

    document.addEventListener("fullscreenchange", onFullscreenChange);
    return () => document.removeEventListener("fullscreenchange", onFullscreenChange);
  }, []);

  return { immersive, toggle };
}
