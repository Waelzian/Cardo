import Page from '../../components/layout/Page';
import PageHead from '../../components/layout/PageHead';
import StateView from '../../components/layout/StateView';
import ProfileForm from '../../components/account/ProfileForm';
import EmailChangeCard from '../../components/account/EmailChangeCard';
import { useAccountProfile } from '../../hooks';

export default function ProfilePage() {
  const profile = useAccountProfile();

  if (profile.isLoading) {
    return (
      <Page>
        <PageHead title="个人资料" />
        <StateView kind="loading" variant="form" framed />
      </Page>
    );
  }

  if (profile.isError || !profile.data) {
    return (
      <Page>
        <PageHead title="个人资料" />
        <StateView kind="error" onRetry={() => profile.refetch()} />
      </Page>
    );
  }

  return (
    <Page>
      <PageHead title="个人资料" />
      <div className="stack">
        <ProfileForm profile={profile.data} />
        <EmailChangeCard profile={profile.data} />
      </div>
    </Page>
  );
}
