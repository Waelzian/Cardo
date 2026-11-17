const CHANNEL_NAME = 'mc609-session';

type Handler = () => void;

/** 通知其他标签页活动账号已变化；Cookie 本身不会触发 storage 事件。 */
export function announceSessionChange() {
  if (typeof BroadcastChannel === 'undefined') {
    return;
  }

  const channel = new BroadcastChannel(CHANNEL_NAME);
  channel.postMessage('changed');
  channel.close();
}

export function subscribeSessionChange(handler: Handler) {
  if (typeof BroadcastChannel === 'undefined') {
    return () => undefined;
  }

  const channel = new BroadcastChannel(CHANNEL_NAME);
  channel.onmessage = () => handler();
  return () => channel.close();
}
