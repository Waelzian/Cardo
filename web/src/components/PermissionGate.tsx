import { Navigate, useNavigate } from 'react-router-dom';
import { Button } from 'antd';
import { useSession } from '../hooks';
import { adminHome, hasPermission, permissionLabel } from '../lib/permissions';
import StateView from './layout/StateView';

export default function PermissionGate({
  permission,
  children,
}: {
  permission: string;
  children: React.ReactNode;
}) {
  const session = useSession();
  const navigate = useNavigate();

  if (!session.data) {
    return <Navigate to="/login" replace />;
  }

  if (!hasPermission(session.data, permission)) {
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
