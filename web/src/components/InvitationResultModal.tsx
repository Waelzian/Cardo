import { Alert, App as AntApp, Button, Input, Modal, Space, Typography } from 'antd';
import { CopyOutlined } from '@ant-design/icons';
import { copyText } from '../lib/clipboard';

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
  const { message } = AntApp.useApp();

  const copy = async () => {
    if (!invitation) {
      return;
    }

    if (await copyText(invitation.url)) {
      message.success('已复制。');
    } else {
      message.error('复制没有完成，请手动选择文本复制。');
    }
  };

  return (
    <Modal
      open={Boolean(invitation)}
      title={title}
      onCancel={onClose}
      maskClosable={false}
      keyboard={false}
      footer={
        <Space>
          <Button onClick={onClose}>关闭</Button>
          <Button type="primary" icon={<CopyOutlined />} onClick={copy}>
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
            <Alert type="warning" showIcon message="邀请未通过邮件发送，请把链接交给用户本人。" />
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
