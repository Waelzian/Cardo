import type { ThemeConfig } from 'antd';

const fontFamily =
  '-apple-system, BlinkMacSystemFont, "Segoe UI", "Microsoft YaHei", "PingFang SC", "Noto Sans SC", sans-serif';

/**
 * 全局 Ant Design 主题。页面不逐页覆盖样式，所有控件从这里继承皮肤。
 * 设计依据见 docs/界面设计规范.md。
 */
export const themeConfig: ThemeConfig = {
  token: {
    colorPrimary: '#1b3fa8',
    colorInfo: '#1b3fa8',
    colorSuccess: '#1a7f37',
    colorWarning: '#a15c00',
    colorError: '#b42318',
    colorSuccessBg: '#eaf3ed',
    colorSuccessBorder: '#bcd4c5',
    colorWarningBg: '#faf0e2',
    colorWarningBorder: '#e3cba8',
    colorErrorBg: '#faecea',
    colorErrorBorder: '#eec4bf',
    colorInfoBg: '#e8ecf8',
    colorInfoBorder: '#bcc6e0',
    colorTextBase: '#17191c',
    colorText: '#17191c',
    colorTextSecondary: '#55595e',
    colorTextTertiary: '#797e85',
    colorTextQuaternary: '#9aa0a6',
    colorBorder: '#dbdddf',
    colorBorderSecondary: '#e8e9e7',
    colorBgBase: '#ffffff',
    colorBgLayout: '#f4f5f3',
    colorBgContainer: '#ffffff',
    colorFillAlter: '#f7f7f5',
    colorFillSecondary: '#eef0ee',
    colorLink: '#1b3fa8',
    colorLinkHover: '#15307f',
    borderRadius: 6,
    borderRadiusLG: 8,
    borderRadiusSM: 3,
    controlHeight: 36,
    fontFamily,
    fontSize: 14,
    lineHeight: 1.65,
    boxShadow: '0 18px 48px rgba(23, 25, 28, 0.2)',
    boxShadowSecondary: '0 18px 48px rgba(23, 25, 28, 0.2)',
    motionEaseOut: 'cubic-bezier(0.22, 1, 0.36, 1)',
    motionDurationMid: '0.16s',
    motionDurationSlow: '0.24s',
    wireframe: false,
  },
  components: {
    Button: {
      borderRadius: 6,
      controlHeight: 36,
      fontWeight: 500,
      defaultShadow: 'none',
      primaryShadow: 'none',
      dangerShadow: 'none',
    },
    Input: {
      borderRadius: 6,
      controlHeight: 36,
      activeShadow: '0 0 0 3px rgba(27, 63, 168, 0.15)',
      hoverBorderColor: '#a9adb2',
      activeBorderColor: '#1b3fa8',
    },
    InputNumber: {
      borderRadius: 6,
      controlHeight: 36,
      activeShadow: '0 0 0 3px rgba(27, 63, 168, 0.15)',
      hoverBorderColor: '#a9adb2',
      activeBorderColor: '#1b3fa8',
    },
    Select: {
      borderRadius: 6,
      controlHeight: 36,
      optionSelectedBg: '#e8ecf8',
      optionActiveBg: '#f4f5f3',
    },
    Table: {
      headerBg: 'transparent',
      headerColor: '#797e85',
      headerSplitColor: 'transparent',
      rowHoverBg: '#fafaf8',
      borderColor: '#dbdddf',
      headerBorderRadius: 0,
      cellPaddingBlock: 10,
      cellPaddingBlockMD: 10,
      cellPaddingInline: 16,
    },
    Tabs: {
      inkBarColor: '#1b3fa8',
      itemSelectedColor: '#17191c',
      itemHoverColor: '#1b3fa8',
      titleFontSize: 14,
    },
    Menu: {
      itemBorderRadius: 6,
      itemSelectedBg: '#e8ecf8',
      itemSelectedColor: '#1b3fa8',
      itemHoverBg: '#f4f5f3',
      itemHeight: 36,
      itemMarginInline: 8,
      itemPaddingInline: 12,
    },
    Card: {
      borderRadiusLG: 8,
      paddingLG: 24,
    },
    Modal: {
      borderRadiusLG: 10,
    },
    Tag: {
      borderRadiusSM: 3,
    },
    Form: {
      labelColor: '#55595e',
      labelFontSize: 13,
      verticalLabelPadding: '0 0 7px',
    },
    Descriptions: {
      labelBg: '#f7f7f5',
    },
    Layout: {
      headerBg: '#ffffff',
      siderBg: '#ffffff',
      bodyBg: '#f4f5f3',
    },
    Switch: {
      trackMinWidth: 40,
    },
  },
};
