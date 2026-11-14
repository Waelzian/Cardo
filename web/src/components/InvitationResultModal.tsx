import { Alert, Button, Input, Modal, Space, Typography } from 'antd';
import { CopyOutlined } from '@ant-design/icons';

interface InvitationValue {
  url: string;
  expiresAt: string;
  emailSent: boolean;
}

interface Props {
  invitation: InvitationValue | null;
  onClose: () => void;
  title: string;
}

export default function InvitationResultModal({ invitation, onClose, title }: Props) {
  return (
    <Modal
      open={Boolean(invitation)}
      title={title}
      onCancel={onClose}
      footer={
        <Space>
          <Button onClick={onClose}>关闭</Button>
          <Button
            type="primary"
            icon={<CopyOutlined />}
            onClick={async () => {
              if (invitation) {
                await navigator.clipboard.writeText(invitation.url);
              }
            }}
          >
            复制链接
          </Button>
        </Space>
      }
      width={560}
    >
      {invitation ? (
        <Space direction="vertical" size={12} style={{ width: '100%' }}>
          {invitation.emailSent ? (
            <Alert type="success" showIcon message="邀请邮件已发送到用户邮箱。" />
          ) : (
            <Alert
              type="warning"
              showIcon
              message="未发送邮件"
              description="请复制下面的链接，通过内部渠道交给用户。链接只能使用一次。"
            />
          )}

          <Input.TextArea readOnly value={invitation.url} autoSize={{ minRows: 2, maxRows: 4 }} />

          <Typography.Text type="secondary">
            有效期至 {new Date(invitation.expiresAt).toLocaleString('zh-CN', { hour12: false })}
          </Typography.Text>
        </Space>
      ) : null}
    </Modal>
  );
}
