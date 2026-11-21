import { useState } from 'react';
import { Tabs } from 'antd';
import Page from '../../../components/layout/Page';
import PageHead from '../../../components/layout/PageHead';
import GatewayConfigStatusBar from '../../../components/admin/gateway/GatewayConfigStatusBar';
import ChangesetTab from '../../../components/admin/gateway/publish/ChangesetTab';
import PublishHistoryTab from '../../../components/admin/gateway/publish/PublishHistoryTab';

export default function PublishPage() {
  const [activeTab, setActiveTab] = useState<'changes' | 'history'>('changes');

  return (
    <Page>
      <PageHead title="配置发布" />

      <GatewayConfigStatusBar />

      <Tabs
        activeKey={activeTab}
        onChange={(key) => setActiveTab(key as 'changes' | 'history')}
        items={[
          {
            key: 'changes',
            label: '待发布变更',
            children: <ChangesetTab onChanged={() => setActiveTab('history')} />,
          },
          {
            key: 'history',
            label: '发布记录',
            children: <PublishHistoryTab onGoChanges={() => setActiveTab('changes')} />,
          },
        ]}
      />
    </Page>
  );
}
