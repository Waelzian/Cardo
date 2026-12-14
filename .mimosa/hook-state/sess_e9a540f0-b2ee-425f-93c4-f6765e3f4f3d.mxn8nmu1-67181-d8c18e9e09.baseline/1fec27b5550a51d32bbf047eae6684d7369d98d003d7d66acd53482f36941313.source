export type PopupPosition = {
  left: number;
  width: number;
  maxHeight: number;
  below: boolean;
  top?: number;
  bottom?: number;
};

const POPUP_GAP = 6;
const POPUP_MIN_WIDTH = 192;
const POPUP_MAX_HEIGHT = 320;

/** 下拉浮层的位置：优先向下翻开，下方空间不足时向上。 */
export function computePopupPosition(trigger: HTMLElement): PopupPosition {
  const rect = trigger.getBoundingClientRect();
  const width = Math.max(POPUP_MIN_WIDTH, Math.min(rect.width, window.innerWidth - 16));
  const spaceBelow = window.innerHeight - rect.bottom - 8;
  const spaceAbove = rect.top - 8;
  const below = spaceBelow >= 240 || spaceBelow >= spaceAbove;
  const available = Math.max(120, (below ? spaceBelow : spaceAbove) - POPUP_GAP);

  return {
    left: Math.max(8, Math.min(rect.left, window.innerWidth - width - 8)),
    width,
    maxHeight: Math.min(POPUP_MAX_HEIGHT, available),
    below,
    top: below ? rect.bottom + POPUP_GAP : undefined,
    bottom: below ? undefined : window.innerHeight - rect.top + POPUP_GAP,
  };
}
