import Page from '../../components/layout/Page';
import PageHead from '../../components/layout/PageHead';
import StateView from '../../components/layout/StateView';
import AuthorizationList from '../../components/account/AuthorizationList';
import { useAccountAuthorizations } from '../../hooks';

export default function AuthorizationsPage() {
  const authorizations = useAccountAuthorizations();

  if (authorizations.isLoading) {
    return (
      <Page>
        <PageHead title="已授权客户端" />
        <StateView kind="loading" rows={6} columns={3} />
      </Page>
    );
  }

  if (authorizations.isError || !authorizations.data) {
    return (
      <Page>
        <PageHead title="已授权客户端" />
        <StateView kind="error" onRetry={() => authorizations.refetch()} />
      </Page>
    );
  }

  return (
    <Page>
      <PageHead title="已授权客户端" />
      {authorizations.data.length === 0 ? (
        <StateView kind="empty" title="还没有授权过客户端。" />
      ) : (
        <AuthorizationList clients={authorizations.data} />
      )}
    </Page>
  );
}
