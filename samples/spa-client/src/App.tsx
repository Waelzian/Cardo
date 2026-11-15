import { useEffect, useRef, useState } from 'react';
import type { User } from 'oidc-client-ts';
import { userManager } from './auth';
import './styles.css';

export default function App() {
  const [user, setUser] = useState<User | null>(null);
  const [loading, setLoading] = useState(true);
  const [error, setError] = useState<string | null>(null);
  const [refreshed, setRefreshed] = useState<{ accessToken: string; hasRefresh: boolean } | null>(null);
  const [refreshing, setRefreshing] = useState(false);
  const callbackHandled = useRef(false);

  useEffect(() => {
    if (callbackHandled.current) {
      return;
    }

    callbackHandled.current = true;

    const run = async () => {
      try {
        if (window.location.pathname === '/callback') {
          const signedIn = await userManager.signinRedirectCallback();
          window.history.replaceState({}, '', '/');
          setUser(signedIn);
        } else {
          setUser(await userManager.getUser());
        }
      } catch (cause) {
        setError(cause instanceof Error ? cause.message : '登录回调处理失败。');
      } finally {
        setLoading(false);
      }
    };

    void run();
  }, []);

  async function refreshAccessToken() {
    if (!user?.refresh_token) {
      return;
    }

    setRefreshing(true);
    setError(null);
    setRefreshed(null);

    try {
      const body = new URLSearchParams({
        grant_type: 'refresh_token',
        client_id: 'demo-spa',
        refresh_token: user.refresh_token,
      });

      const response = await fetch('http://localhost:5080/connect/token', {
        method: 'POST',
        headers: { 'Content-Type': 'application/x-www-form-urlencoded' },
        body,
      });
      const payload = await response.json();

      if (!response.ok) {
        throw new Error(payload.error_description ?? payload.error ?? '刷新失败。');
      }

      setRefreshed({
        accessToken: payload.access_token,
        hasRefresh: Boolean(payload.refresh_token),
      });
    } catch (cause) {
      setError(cause instanceof Error ? cause.message : '刷新失败。');
    } finally {
      setRefreshing(false);
    }
  }

  if (loading) {
    return (
      <div className="page">
        <div className="card">加载中…</div>
      </div>
    );
  }

  return (
    <div className="page">
      <div className="card">
        <h1>MC609 OIDC SPA 示例</h1>
        <p className="muted">
          公开客户端 + 授权码 + PKCE；令牌保存在 sessionStorage；不使用 iframe 静默续期，刷新走 refresh token。
        </p>

        {error ? <div className="error">{error}</div> : null}

        {!user ? (
          <button onClick={() => void userManager.signinRedirect()}>使用 MC609 登录</button>
        ) : (
          <>
            <div className="row">
              <span>用户</span>
              <strong>{String(user.profile.name ?? user.profile.preferred_username ?? user.profile.sub)}</strong>
            </div>
            <div className="row">
              <span>sub</span>
              <code>{String(user.profile.sub)}</code>
            </div>
            <div className="row">
              <span>access token</span>
              <code>{truncate(user.access_token)}</code>
            </div>
            <div className="row">
              <span>refresh token</span>
              <span>{user.refresh_token ? '已获取（离线访问）' : '未获取'}</span>
            </div>
            <div className="row">
              <span>ID token</span>
              <code>{truncate(user.id_token)}</code>
            </div>

            <h2>userinfo</h2>
            <pre>{JSON.stringify(user.profile, null, 2)}</pre>

            <div className="actions">
              <button onClick={() => void refreshAccessToken()} disabled={!user.refresh_token || refreshing}>
                {refreshing ? '刷新中…' : '刷新 access token'}
              </button>
              <button className="secondary" onClick={() => void userManager.signoutRedirect()}>
                退出
              </button>
            </div>

            {refreshed ? (
              <div className="refresh-result">
                <strong>刷新成功</strong>
                <div>
                  新 access token：<code>{truncate(refreshed.accessToken)}</code>
                </div>
                <div>是否返回新 refresh token：{refreshed.hasRefresh ? '是' : '否'}</div>
              </div>
            ) : null}
          </>
        )}
      </div>
    </div>
  );
}

function truncate(value?: string) {
  return !value ? '—' : value.length <= 48 ? value : `${value.slice(0, 48)}…`;
}
