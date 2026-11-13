import { useQuery } from '@tanstack/react-query';
import { Button, Card, Col, Descriptions, Row, Space, Statistic, Tag, Typography } from 'antd';
import { ReloadOutlined } from '@ant-design/icons';
import { api } from '../api/client';

function formatDuration(totalSeconds: number) {
  const seconds = Math.max(0, Math.floor(totalSeconds));
  const days = Math.floor(seconds / 86400);
  const hours = Math.floor((seconds % 86400) / 3600);
  const minutes = Math.floor((seconds % 3600) / 60);

  if (days > 0) {
    return `${days} 天 ${hours} 小时`;
  }

  if (hours > 0) {
    return `${hours} 小时 ${minutes} 分钟`;
  }

  return `${minutes} 分钟`;
}

function formatDate(value: string | null | undefined) {
  if (!value) {
    return '—';
  }

  const date = new Date(value);
  return Number.isNaN(date.getTime())
    ? '—'
    : date.toLocaleString('zh-CN', { hour12: false });
}

export default function DashboardPage() {
  const info = useQuery({ queryKey: ['platform-info'], queryFn: api.platformInfo });
  const data = info.data;

  return (
    <Space direction="vertical" size={16} style={{ width: '100%' }}>
      <Space style={{ width: '100%', justifyContent: 'space-between' }}>
        <Typography.Title level={4} style={{ margin: 0 }}>
          平台概览
        </Typography.Title>
        <Button icon={<ReloadOutlined />} onClick={() => info.refetch()} loading={info.isFetching}>
          刷新
        </Button>
      </Space>

      <Row gutter={16}>
        <Col xs={24} sm={12} lg={6}>
          <Card>
            <Statistic title="用户总数" value={data?.userCount ?? 0} />
          </Card>
        </Col>
        <Col xs={24} sm={12} lg={6}>
          <Card>
            <Statistic title="运行时长" value={formatDuration(data?.uptimeSeconds ?? 0)} />
          </Card>
        </Col>
        <Col xs={24} sm={12} lg={6}>
          <Card>
            <Statistic
              title="数据库"
              value={data?.databaseVersion ? '已连接' : '不可用'}
              valueStyle={{ color: data?.databaseVersion ? '#237804' : '#cf1322' }}
            />
          </Card>
        </Col>
        <Col xs={24} sm={12} lg={6}>
          <Card>
            <Statistic title="平台版本" value={data?.version ?? '—'} />
          </Card>
        </Col>
      </Row>

      <Card title="平台信息" loading={info.isLoading}>
        <Descriptions column={2} bordered size="middle">
          <Descriptions.Item label="平台名称">{data?.platformName ?? '—'}</Descriptions.Item>
          <Descriptions.Item label="访问地址">{data?.publicBaseUrl ?? '—'}</Descriptions.Item>
          <Descriptions.Item label="初始化时间">{formatDate(data?.initializedAt)}</Descriptions.Item>
          <Descriptions.Item label="服务器时间">{formatDate(data?.serverTime)}</Descriptions.Item>
          <Descriptions.Item label="数据库版本" span={2}>
            {data?.databaseVersion ? (
              <Tag color="green">{data.databaseVersion}</Tag>
            ) : (
              <Tag color="red">不可用</Tag>
            )}
          </Descriptions.Item>
        </Descriptions>
      </Card>
    </Space>
  );
}
