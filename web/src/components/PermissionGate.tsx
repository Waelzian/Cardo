import { Navigate } from 'react-router-dom';
import { useSession } from '../hooks';
import { adminHome, hasPermission } from '../lib/permissions';

export default function PermissionGate({
  permission,
  children,
}: {
  permission: string;
  children: React.ReactNode;
}) {
  const session = useSession();

  if (!session.data) {
    return <Navigate to="/login" replace />;
  }

  if (!hasPermission(session.data, permission)) {
    return <Navigate to={adminHome(session.data)} replace />;
  }

  return <>{children}</>;
}
