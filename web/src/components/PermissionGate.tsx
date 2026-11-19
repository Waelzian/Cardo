import { Navigate, useNavigate } from 'react-router-dom';
import { Button } from 'antd';
import { useSession } from '../hooks';
import { adminHome, hasPermission, permissionLabel } from '../lib/permissions';
import StateView from './layout/StateView';

export default function PermissionGate({
  permission,
  children,
  fallback = 'page',
}: {
  permission: string;
  children: React.ReactNode;
  /** 无权限时的表现：page 渲染提示页（路由门禁），hidden 不渲染任何内容（动作门禁）。 */
  fallback?: 'page' | 'hidden';
}) {
  const session = useSession();
  const navigate = useNavigate();

  if (!session.data) {
    return fallback === 'hidden' ? null : <Navigate to="/login" replace />;
  }

  if (!hasPermission(session.data, permission)) {
    if (fallback === 'hidden') {
      return null;
    }

    return (
      <StateView
        kind="no-permission"
        title={`需要${permissionLabel(permission)}权限。`}
        action={
          <Button onClick={() => navigate(adminHome(session.data))}>
            返回可访问页面
          </Button>
        }
      />
    );
  }

  return <>{children}</>;
}
