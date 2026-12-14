import { useCallback, useRef, type RefCallback, type RefObject } from "react";
import { prefersReducedMotion } from "./useReducedMotion";

const EXIT_GUARD_MS = 400;

type ExitState<T extends HTMLElement> = { node: T | null; pending: HTMLElement | null };

/**
 * 进出站：节点被 React 移除时留下一份不可交互的副本，让它播完退场动画。
 *
 * 卸载时 React 先把 ref 置空、再移除 DOM，所以这里还读得到最终的 DOM 与表单值。
 * 副本在微任务里才挂上：StrictMode 的“假卸载”与重新挂载会先把它取消。
 * 传入 target 时同时维护一个普通 ref，供外部查询当前节点。
 */
export function useExitRef<T extends HTMLElement>(target?: RefObject<T | null>): RefCallback<T> {
  const state = useRef<ExitState<T>>({ node: null, pending: null });

  return useCallback((node: T | null) => {
    const current = state.current;

    if (node) {
      current.node = node;
      current.pending = null;
      if (target) {
        target.current = node;
      }
      return;
    }

    const removed = current.node;
    current.node = null;
    if (target) {
      target.current = null;
    }

    if (!removed || !removed.isConnected || prefersReducedMotion()) {
      return;
    }

    // 画布与终端的位图复制不了，退场会闪成空白，这类内容直接关闭。
    if (removed.querySelector("canvas, video, .xterm")) {
      return;
    }

    const ghost = buildGhost(removed);
    const parent = removed.parentElement ?? document.body;
    current.pending = ghost;

    queueMicrotask(() => {
      if (current.pending !== ghost) {
        return;
      }

      current.pending = null;
      parent.appendChild(ghost);
      // 只认副本自己的动画结束，内部元素的动画事件会冒泡上来。
      ghost.addEventListener("animationend", (event) => {
        if (event.target === ghost) {
          ghost.remove();
        }
      });
      window.setTimeout(() => ghost.remove(), EXIT_GUARD_MS);
    });
  }, [target]);
}

function buildGhost(node: HTMLElement) {
  const ghost = node.cloneNode(true) as HTMLElement;

  // cloneNode 不带输入框的实时值，逐个同步，避免退场瞬间输入内容变空。
  const live = node.querySelectorAll<HTMLInputElement>("input, textarea, select");
  ghost.querySelectorAll<HTMLInputElement>("input, textarea, select").forEach((clone, index) => {
    const source = live[index];
    if (!source) {
      return;
    }
    clone.value = source.value;
    if ("checked" in source) {
      clone.checked = source.checked;
    }
  });

  ghost.classList.add("m-ghost");
  ghost.removeAttribute("id");
  ghost.querySelectorAll("[id]").forEach((element) => element.removeAttribute("id"));
  ghost.setAttribute("aria-hidden", "true");
  ghost.inert = true;

  const zIndex = Number.parseInt(window.getComputedStyle(node).zIndex, 10);
  if (Number.isFinite(zIndex) && zIndex > 0) {
    ghost.style.zIndex = String(zIndex - 1);
  }

  return ghost;
}
